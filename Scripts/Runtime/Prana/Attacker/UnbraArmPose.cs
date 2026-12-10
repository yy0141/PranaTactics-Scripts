using System;
using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// ウンブラの発動中だけ、移動アニメーションの上から片腕を操作します。
    /// </summary>
    public sealed class UnbraArmPose
    {
        private readonly Transform _upperArm;
        private readonly Transform _forearm;
        private readonly Transform _hand;
        private readonly Transform _hips;
        private readonly float _side;
        private readonly Quaternion _wristBasis;
        private readonly float _subInwardSign;
        private readonly bool _usesSakuGrip;
        private Quaternion _upperRotation;
        private Quaternion _forearmRotation;
        private Quaternion _handRotation;
        private Vector3 _upperPosition;
        private bool _applied;

        /// <summary>
        /// 使用する腕と、手の甲を上へ向けるための手首の基準を取得します。
        /// </summary>
        private UnbraArmPose(Transform model, Transform upperArm, Transform forearm, Transform hand, Transform hips, bool isMain, bool usesSakuGrip)
        {
            _upperArm = upperArm;
            _forearm = forearm;
            _hand = hand;
            _hips = hips;
            _side = isMain ? 1.0f : -1.0f;
            _usesSakuGrip = usesSakuGrip;
            Quaternion handRotation = hand.rotation;
            Vector3 forearmPosition = forearm.position;
            Vector3 handPosition = hand.position;
            foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform[] bones = skin.bones;
                int handIndex = Array.IndexOf(bones, hand);
                int forearmIndex = Array.IndexOf(bones, forearm);
                Matrix4x4[] bind = skin.sharedMesh != null ? skin.sharedMesh.bindposes : Array.Empty<Matrix4x4>();
                if (handIndex < 0 || forearmIndex < 0 || handIndex >= bind.Length || forearmIndex >= bind.Length)
                {
                    continue;
                }
                Matrix4x4 handRest = skin.transform.localToWorldMatrix * bind[handIndex].inverse;
                handRotation = handRest.rotation;
                handPosition = handRest.GetPosition();
                forearmPosition = (skin.transform.localToWorldMatrix * bind[forearmIndex].inverse).GetPosition();
                break;
            }
            Vector3 axis = (handPosition - forearmPosition).normalized;
            Vector3 back = Vector3.ProjectOnPlane(model.forward, axis).normalized;
            Quaternion wristFrame = Quaternion.LookRotation(axis, back);
            _wristBasis = Quaternion.Inverse(wristFrame) * handRotation;
            _subInwardSign = Mathf.Sign(Vector3.Dot(wristFrame * Vector3.right, model.right));
        }

        /// <summary>
        /// 骨格が対応している場合だけ、メインの右腕またはサブの左腕を取得します。
        /// </summary>
        public static UnbraArmPose Create(Transform model, bool isMain, bool usesSakuGrip)
        {
            if (model == null)
            {
                return null;
            }
            string side = isMain ? "Right" : "Left";
            Transform hand = null;
            Transform hips = null;
            foreach (Transform bone in model.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == side + "Hand")
                {
                    hand = bone;
                }
                else if (bone.name == "Hips")
                {
                    hips = bone;
                }
            }
            Transform forearm = hand != null ? hand.parent : null;
            Transform upperArm = forearm != null ? forearm.parent : null;
            return upperArm != null && hips != null && upperArm.name == side + "Arm" && forearm.name == side + "ForeArm"
                ? new UnbraArmPose(model, upperArm, forearm, hand, hips, isMain, usesSakuGrip)
                : null;
        }

        /// <summary>
        /// 短剣の振りまたは鞭の突き出しを適用し、刃の根元に使う手元の位置を返します。
        /// </summary>
        public Vector3 Apply(Transform aim, AttackerSlashMode mode, float time, Camera firstPersonCamera, Transform katana)
        {
            Restore();
            if (_hand == null || _upperArm == null || _forearm == null)
            {
                return aim.position;
            }
            SaveAnimatedPose();

            Vector3 shoulder = _upperArm.position;
            float upperLength = Vector3.Distance(shoulder, _forearm.position);
            float lowerLength = Vector3.Distance(_forearm.position, _hand.position);
            if (upperLength < 0.0001f || lowerLength < 0.0001f)
            {
                return _hand.position;
            }
            bool whip = mode == AttackerSlashMode.Whip;
            bool isKatana = mode == AttackerSlashMode.Katana;
            float weight = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.0f, 0.14f, time)) *
                (1.0f - Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.73f, 1.0f, time)));
            float swing = Mathf.SmoothStep(0.0f, 1.0f,
                isKatana ? Mathf.InverseLerp(0.06f, 0.32f, time) : Mathf.InverseLerp(0.12f, 0.70f, time));
            float yaw = whip ? 0.0f : _side * Mathf.Lerp(-70.0f, 70.0f, swing);
            Vector3 forward = aim.rotation * Quaternion.Euler(0.0f, yaw, 0.0f) * Vector3.forward;
            Vector3 direction = (forward + Vector3.down * (whip ? 0.06f : 0.2f)).normalized;
            float reach = (upperLength + lowerLength) * (whip ? 0.98f : 0.85f);
            Vector3 bend = Vector3.ProjectOnPlane(aim.right * _side - Vector3.up, direction).normalized;
            float elbowDistance = (upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2.0f * reach);
            float elbowOffset = Mathf.Sqrt(Mathf.Max(0.0f, upperLength * upperLength - elbowDistance * elbowDistance));
            Vector3 elbow = shoulder + direction * elbowDistance + bend * elbowOffset;
            Vector3 wrist = shoulder + direction * reach;

            Quaternion upper = Quaternion.FromToRotation(_forearm.position - shoulder, elbow - shoulder) * _upperArm.rotation;
            _upperArm.rotation = upper;
            Quaternion lower = Quaternion.FromToRotation(_hand.position - _forearm.position, wrist - _forearm.position) * _forearm.rotation;
            _forearm.rotation = lower;
            if (whip)
            {
                _hand.rotation = Quaternion.LookRotation(forward, aim.up) * _wristBasis;
            }
            else if (isKatana)
            {
                Vector3 bladeDirection = (forward + aim.up * 0.25f).normalized;
                Vector3 gripDirection = Vector3.Cross(bladeDirection * _side, aim.up).normalized;
                Vector3 gripUp = Vector3.Cross(gripDirection, bladeDirection * _side).normalized;
                _hand.rotation = Quaternion.LookRotation(gripDirection, gripUp) * _wristBasis;
            }
            _upperArm.localRotation = Quaternion.Slerp(_upperRotation, _upperArm.localRotation, weight);
            _forearm.localRotation = Quaternion.Slerp(_forearmRotation, _forearm.localRotation, weight);
            _hand.localRotation = Quaternion.Slerp(_handRotation, _hand.localRotation, weight);
            if (firstPersonCamera != null)
            {
                PositionFirstPersonArm(firstPersonCamera, shoulder, upperLength + lowerLength, weight);
            }
            if (katana != null)
            {
                PositionKatana(katana, lowerLength);
            }
            if (_usesSakuGrip && _side < 0.0f)
            {
                return GetSubHandOrigin(whip, lowerLength);
            }
            Vector3 handOrigin = _hand.position + direction * lowerLength * 0.12f;
            return whip ? handOrigin + aim.up * lowerLength * 0.10f : handOrigin;
        }

        /// <summary>
        /// 腰の使用側斜め前で、手のひらの下に置くShooter弾の中心を取得します。
        /// </summary>
        public Vector3 GetShooterOrigin(Transform facing, float cubeHalfHeight)
        {
            Vector3 forward = GetHorizontalForward(facing);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float forearmLength = Vector3.Distance(_forearm.position, _hand.position);
            float armLength = Vector3.Distance(_upperArm.position, _forearm.position) + forearmLength;
            Vector3 wrist = _hips.position + (forward * 0.66f + right * (_side * 0.53f)) * armLength;
            wrist = _upperArm.position + Vector3.ClampMagnitude(wrist - _upperArm.position, armLength * 0.96f);
            return wrist + GetPalmOffset(forward, forearmLength, cubeHalfHeight);
        }

        /// <summary>
        /// Shooter弾の上へ手を出し、手の甲を上へ向けます。
        /// </summary>
        public Vector3 ApplyShooter(Transform facing, Vector3 cubePosition, float cubeHalfHeight, float weight, Camera camera)
        {
            Restore();
            Vector3 forward = GetHorizontalForward(facing);
            float lowerLength = Vector3.Distance(_forearm.position, _hand.position);
            Vector3 palmOffset = GetPalmOffset(forward, lowerLength, cubeHalfHeight);
            ReachWithHand(cubePosition - palmOffset, Vector3.Cross(Vector3.up, forward) * _side - forward,
                Quaternion.LookRotation(forward, Vector3.up), weight, camera);
            return _hand.position + palmOffset;
        }

        /// <summary>
        /// 使用側の胸の斜め前で、相手を向く手のひらの発射位置を取得します。
        /// </summary>
        public Vector3 GetPalmShotOrigin(Transform facing, Vector3 target)
        {
            GetPalmShotPose(facing, target, out Vector3 wrist, out Quaternion handFrame);
            float forearm = Vector3.Distance(_forearm.position, _hand.position);
            return wrist + GetPalmMuzzleOffset(handFrame, forearm);
        }

        /// <summary>
        /// 胸の前へ手を出して相手へ手のひらを向け、描画上の発射位置を取得します。
        /// </summary>
        public Vector3 ApplyPalmShot(Transform facing, Vector3 target, float weight, Camera camera)
        {
            Restore();
            GetPalmShotPose(facing, target, out Vector3 wrist, out Quaternion handFrame);
            Vector3 forward = GetHorizontalForward(facing);
            ReachWithHand(wrist, Vector3.Cross(Vector3.up, forward) * _side - Vector3.up, handFrame, weight, camera);
            Quaternion posedHandFrame = _hand.rotation * Quaternion.Inverse(_wristBasis);
            return _hand.position + GetPalmMuzzleOffset(posedHandFrame, Vector3.Distance(_forearm.position, _hand.position));
        }

        private static Vector3 GetPalmMuzzleOffset(Quaternion handFrame, float forearmLength)
        {
            return handFrame * new Vector3(0.0f, -0.16f, 0.28f) * forearmLength;
        }

        private void GetPalmShotPose(Transform facing, Vector3 target, out Vector3 wrist, out Quaternion handFrame)
        {
            Vector3 forward = GetHorizontalForward(facing);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 shoulder = _upperArm.position;
            float armLength = Vector3.Distance(shoulder, _forearm.position) + Vector3.Distance(_forearm.position, _hand.position);
            Vector3 chest = _hips.position + Vector3.up * ((shoulder.y - _hips.position.y) * 0.76f);
            wrist = chest + (forward * 0.72f + right * (_side * 0.49f)) * armLength;
            wrist = shoulder + Vector3.ClampMagnitude(wrist - shoulder, armLength * 0.95f);
            Vector3 aim = (target - wrist).normalized;
            Vector3 fingers = Vector3.ProjectOnPlane(Vector3.up, aim);
            if (fingers.sqrMagnitude < 0.0001f || aim.sqrMagnitude < 0.0001f)
            {
                aim = forward;
                fingers = Vector3.up;
            }
            handFrame = Quaternion.LookRotation(fingers, -aim);
        }

        private void ReachWithHand(Vector3 target, Vector3 elbowHint, Quaternion handFrame, float weight, Camera camera)
        {
            SaveAnimatedPose();
            Vector3 shoulder = _upperArm.position;
            float upperLength = Vector3.Distance(shoulder, _forearm.position);
            float lowerLength = Vector3.Distance(_forearm.position, _hand.position);
            if (upperLength < 0.0001f || lowerLength < 0.0001f)
            {
                return;
            }

            Vector3 reach = target - shoulder;
            Vector3 direction = reach.normalized;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.0001f,
                (upperLength + lowerLength) * 0.98f);
            Vector3 bend = Vector3.ProjectOnPlane(elbowHint, direction).normalized;
            float along = (upperLength * upperLength + distance * distance - lowerLength * lowerLength) / (2.0f * distance);
            Vector3 elbow = shoulder + direction * along + bend * Mathf.Sqrt(Mathf.Max(0.0f, upperLength * upperLength - along * along));
            Vector3 wrist = shoulder + direction * distance;
            _upperArm.rotation = Quaternion.FromToRotation(_forearm.position - shoulder, elbow - shoulder) * _upperArm.rotation;
            _forearm.rotation = Quaternion.FromToRotation(_hand.position - _forearm.position, wrist - _forearm.position) * _forearm.rotation;
            _hand.rotation = handFrame * _wristBasis;
            _upperArm.localRotation = Quaternion.Slerp(_upperRotation, _upperArm.localRotation, weight);
            _forearm.localRotation = Quaternion.Slerp(_forearmRotation, _forearm.localRotation, weight);
            _hand.localRotation = Quaternion.Slerp(_handRotation, _hand.localRotation, weight);
            if (camera != null)
            {
                PositionFirstPersonArm(camera, shoulder, upperLength + lowerLength, weight);
            }
        }

        private static Vector3 GetHorizontalForward(Transform facing)
        {
            return Vector3.ProjectOnPlane(facing.forward, Vector3.up).normalized;
        }

        private static Vector3 GetPalmOffset(Vector3 forward, float forearmLength, float cubeHalfHeight)
        {
            return forward * (forearmLength * 0.15f) - Vector3.up * (cubeHalfHeight + forearmLength * 1.0f);
        }

        private void SaveAnimatedPose()
        {
            _upperRotation = _upperArm.localRotation;
            _upperPosition = _upperArm.localPosition;
            _forearmRotation = _forearm.localRotation;
            _handRotation = _hand.localRotation;
            _applied = true;
        }

        /// <summary>
        /// 柄を握る位置と向きを、手首の姿勢と前腕の長さに合わせます。
        /// </summary>
        private void PositionKatana(Transform katana, float forearmLength)
        {
            Quaternion wristFrame = _hand.rotation * Quaternion.Inverse(_wristBasis);
            float lateral = _usesSakuGrip && _side < 0.0f ? 0.30f * _subInwardSign : 0.0f;
            Vector3 gripOffset = new Vector3(lateral, -0.04f, 0.15f);
            Vector3 grip = _hand.position + wristFrame * (gripOffset * forearmLength);
            Quaternion bladeRotation = Quaternion.LookRotation(
                wristFrame * (Vector3.right * _side), wristFrame * (Vector3.up * _side));
            katana.SetPositionAndRotation(grip, bladeRotation);
            katana.localScale = Vector3.one * (forearmLength * 2.3f / Mathf.Abs(katana.parent.lossyScale.x));
        }

        /// <summary>
        /// 左手の形状に合わせた発生点を、手首の回転に追従させます。
        /// </summary>
        /// <remarks>
        /// 左の手袋は手首ボーンより身体側にあるため、バインド姿勢の前腕長に対する位置を使用します。
        /// </remarks>
        private Vector3 GetSubHandOrigin(bool whip, float forearmLength)
        {
            Vector3 wristOffset = new Vector3(0.30f * _subInwardSign, whip ? 0.10f : -0.04f, 0.15f);
            Vector3 handOffset = Quaternion.Inverse(_wristBasis) * wristOffset;
            return _hand.position + _hand.rotation * (handOffset * forearmLength);
        }

        /// <summary>
        /// 攻撃に合わせて手を画面下から出し、攻撃後は画面下へ戻します。
        /// </summary>
        private void PositionFirstPersonArm(Camera camera, Vector3 shoulder, float armLength, float attackWeight)
        {
            Vector3 wrist = _hand.position;
            float depth = camera.nearClipPlane + armLength * 1.2f;
            Vector3 cameraForward = camera.transform.forward;
            Vector3 wristOffset = Vector3.ProjectOnPlane(wrist - shoulder, cameraForward);
            Vector3 projected = camera.WorldToViewportPoint(camera.transform.position + cameraForward * depth + wristOffset);
            float horizontal = Mathf.Clamp(projected.x + _side * 0.14f, 0.19f, 0.81f);
            float attackHeight = Mathf.Clamp(projected.y - 0.17f, 0.26f, 0.57f);
            float vertical = Mathf.Lerp(-0.85f, attackHeight, attackWeight);
            Vector3 visibleWrist = camera.ViewportToWorldPoint(new Vector3(horizontal, vertical, depth));
            _upperArm.position += visibleWrist - wrist;
        }

        /// <summary>
        /// 一時的な腕補正を戻し、次のAnimator評価へ持ち越さないようにします。
        /// </summary>
        public void Restore()
        {
            if (!_applied || _hand == null)
            {
                return;
            }
            _upperArm.localRotation = _upperRotation;
            _upperArm.localPosition = _upperPosition;
            _forearm.localRotation = _forearmRotation;
            _hand.localRotation = _handRotation;
            _applied = false;
        }
    }
}
