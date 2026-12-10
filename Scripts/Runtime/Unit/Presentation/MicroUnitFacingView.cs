using System;
using UnityEngine;

using PranaTactics.Match.Phases;

namespace PranaTactics.Unit.Presentation
{
    /// <summary>
    /// ミクロの身体を移動方向へ、頭だけを視点方向へ向けます。
    /// </summary>
    /// <remarks>
    /// 照準とカメラを持つ論理ユニットは回転せず、表示モデルと頭ボーンだけを操作します。
    /// Animator評価と移動裁定、確認用カメラの更新が終わった後に姿勢を反映します。
    /// </remarks>
    [DefaultExecutionOrder(32000)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MicroUnitBehavior))]
    public sealed class MicroUnitFacingView : MonoBehaviour
    {
        /// <summary>
        /// 身体が移動方向へ旋回する毎秒の角度です。
        /// </summary>
        [SerializeField, Min(0.0f)]
        private float _bodyTurnSpeed = 720.0f;

        /// <summary>
        /// 頭だけで左右を見られる最大角度です。
        /// </summary>
        [SerializeField, Range(0.0f, 90.0f)]
        private float _maximumHeadYaw = 80.0f;

        /// <summary>
        /// 頭だけで上下を見られる最大角度です。
        /// </summary>
        [SerializeField, Range(0.0f, 80.0f)]
        private float _maximumHeadPitch = 45.0f;

        /// <summary>
        /// 頭が視点方向へ追従する毎秒の角度です。
        /// </summary>
        [SerializeField, Min(0.0f)]
        private float _headTurnSpeed = 360.0f;

        private MicroUnitBehavior _microUnit;
        private Transform _body;
        private Transform _head;
        private Camera _viewCamera;
        private Animator _directionalAnimator;
        private Vector3 _airDirection;
        private static readonly int s_moveX = Animator.StringToHash("MoveX");
        private static readonly int s_moveZ = Animator.StringToHash("MoveZ");
        private static readonly int s_falling = Animator.StringToHash("Falling");
        private Quaternion _modelRestRotation;
        private Quaternion _modelRestLocalRotation;

        /// <summary>
        /// 前フレームの補正を次のAnimator評価前に取り除くための姿勢です。
        /// </summary>
        private Quaternion _animatedHeadLocalRotation;
        private Vector3 _previousPosition;
        private float _bodyYaw;
        private float _headYaw;
        private float _headPitch;
        private bool _hasHeadCorrection;
        private bool _wasMicro;

        public bool UsesDirectionalLocomotion => _directionalAnimator != null;

        /// <summary>
        /// モデル固有の軸補正を保存し、HumanoidまたはGenericの頭を取得します。
        /// </summary>
        private void Awake()
        {
            _microUnit = GetComponent<MicroUnitBehavior>();
            if (_microUnit.Model == null)
            {
                enabled = false;
                return;
            }
            _body = _microUnit.Model.transform;
            _modelRestRotation = Quaternion.Inverse(_microUnit.transform.rotation) * _body.rotation;
            _modelRestLocalRotation = _body.localRotation;
            _previousPosition = _microUnit.transform.position;
            _bodyYaw = _microUnit.transform.eulerAngles.y;
            _head = FindHeadBone();
            Animator animator = _body.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.runtimeAnimatorController != null &&
                Array.Exists(animator.parameters, parameter => parameter.nameHash == s_moveX))
            {
                _directionalAnimator = animator;
            }
        }

        /// <summary>
        /// 確認シーンなどで、通常のユニットカメラ以外の視点を指定します。
        /// </summary>
        public void SetViewCamera(Camera viewCamera)
        {
            _viewCamera = viewCamera;
        }

        /// <summary>
        /// Humanoidマッピングを優先し、Genericでは頭ボーン名を解決します。
        /// </summary>
        private Transform FindHeadBone()
        {
            Animator animator = _body.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.isHuman && animator.avatar != null && animator.avatar.isValid)
            {
                return animator.GetBoneTransform(HumanBodyBones.Head);
            }
            foreach (Transform bone in _body.GetComponentsInChildren<Transform>(true))
            {
                string boneName = bone.name;
                int separator = boneName.LastIndexOf(':');
                if (separator >= 0)
                {
                    boneName = boneName.Substring(separator + 1);
                }
                if (string.Equals(boneName, "Head", StringComparison.OrdinalIgnoreCase))
                {
                    return bone;
                }
            }
            return null;
        }

        /// <summary>
        /// 前回の頭補正を外し、アニメーションを毎フレーム元の姿勢から評価します。
        /// </summary>
        private void Update()
        {
            RestoreHeadPose();
        }

        /// <summary>
        /// 実際の水平移動から身体の向きを求め、視点への頭の追従を加えます。
        /// </summary>
        private void LateUpdate()
        {
            if (_body == null)
            {
                return;
            }
            Vector3 position = _microUnit.transform.position;
            Vector3 displacement = position - _previousPosition;
            _previousPosition = position;
            bool isMicro = MatchPhaseManager.Instance != null &&
                MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro && !_microUnit.IsDead;
            if (!isMicro)
            {
                if (_wasMicro)
                {
                    _body.localRotation = _modelRestLocalRotation;
                }
                _wasMicro = false;
                _airDirection = Vector3.zero;
                if (UsesDirectionalLocomotion)
                {
                    _directionalAnimator.SetFloat(s_moveX, 0.0f);
                    _directionalAnimator.SetFloat(s_moveZ, 0.0f);
                    _directionalAnimator.SetFloat(s_falling, 0.0f);
                }
                return;
            }
            if (!_wasMicro)
            {
                _bodyYaw = _microUnit.transform.eulerAngles.y;
                _headYaw = 0.0f;
                _headPitch = 0.0f;
                displacement = Vector3.zero;
                _wasMicro = true;
            }
            float verticalDisplacement = displacement.y;
            displacement.y = 0.0f;
            float deltaTime = Time.deltaTime;
            float speed = _microUnit.UnitStatus != null ? _microUnit.UnitStatus.MoveSpeed : 26.0f;
            Camera view = _viewCamera != null ? _viewCamera : _microUnit.UnitCamera;
            bool isMoving = deltaTime > 0.0f && displacement.magnitude > 0.01f * deltaTime &&
                displacement.magnitude <= Mathf.Max(0.1f, speed) * 4.0f * deltaTime;
            if (UsesDirectionalLocomotion && view != null)
            {
                _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, view.transform.eulerAngles.y, _bodyTurnSpeed * deltaTime);
                UpdateDirectionalMovement(isMoving ? displacement : Vector3.zero, verticalDisplacement, speed, deltaTime);
            }
            else if (isMoving)
            {
                float movementYaw = Mathf.Atan2(displacement.x, displacement.z) * Mathf.Rad2Deg;
                _bodyYaw = Mathf.MoveTowardsAngle(_bodyYaw, movementYaw, _bodyTurnSpeed * deltaTime);
            }
            Quaternion bodyFacing = Quaternion.Euler(0.0f, _bodyYaw, 0.0f);
            _body.rotation = bodyFacing * _modelRestRotation;
            UpdateHeadPose(bodyFacing, deltaTime);
        }

        /// <summary>
        /// 表示上の身体を基準に実移動を分解し、空中では上下動から上昇と降下を選びます。
        /// </summary>
        private void UpdateDirectionalMovement(Vector3 displacement, float verticalDisplacement, float speed, float deltaTime)
        {
            bool airborne = _microUnit.IsAirborne;
            if (displacement.sqrMagnitude > 0.0f || !airborne)
            {
                _airDirection = displacement.normalized;
            }
            Vector3 velocity = airborne
                ? _airDirection
                : Vector3.ClampMagnitude(displacement / Mathf.Max(0.0001f, speed * deltaTime), 1.0f);
            Vector3 local = Quaternion.Euler(0.0f, -_bodyYaw, 0.0f) * velocity;
            _directionalAnimator.SetFloat(s_moveX, local.x, 0.06f, deltaTime);
            _directionalAnimator.SetFloat(s_moveZ, local.z, 0.06f, deltaTime);
            _directionalAnimator.SetFloat(s_falling, airborne && verticalDisplacement < -0.05f * deltaTime ? 1.0f : 0.0f, 0.06f, deltaTime);
        }

        /// <summary>
        /// アニメーションの頭姿勢へ、身体を基準に制限した視点方向の回転を加えます。
        /// </summary>
        private void UpdateHeadPose(Quaternion bodyFacing, float deltaTime)
        {
            Camera view = _viewCamera != null ? _viewCamera : _microUnit.UnitCamera;
            if (_head == null || view == null)
            {
                return;
            }
            Vector3 localDirection = Quaternion.Inverse(bodyFacing) * view.transform.forward;
            float yaw = Mathf.Atan2(localDirection.x, localDirection.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(localDirection.y, new Vector2(localDirection.x, localDirection.z).magnitude) * Mathf.Rad2Deg;
            _headYaw = Mathf.MoveTowards(_headYaw, Mathf.Clamp(yaw, -_maximumHeadYaw, _maximumHeadYaw), _headTurnSpeed * deltaTime);
            _headPitch = Mathf.MoveTowards(_headPitch, Mathf.Clamp(pitch, -_maximumHeadPitch, _maximumHeadPitch), _headTurnSpeed * deltaTime);
            _animatedHeadLocalRotation = _head.localRotation;
            Quaternion correction = bodyFacing * Quaternion.Euler(_headPitch, _headYaw, 0.0f) * Quaternion.Inverse(bodyFacing);
            _head.rotation = correction * _head.rotation;
            _hasHeadCorrection = true;
        }

        /// <summary>
        /// 加算済みの頭姿勢だけを復元し、補正の累積を防ぎます。
        /// </summary>
        private void RestoreHeadPose()
        {
            if (_hasHeadCorrection && _head != null)
            {
                _head.localRotation = _animatedHeadLocalRotation;
            }
            _hasHeadCorrection = false;
        }

        /// <summary>
        /// 表示が無効になった際に、補正前のモデル姿勢へ戻します。
        /// </summary>
        private void OnDisable()
        {
            RestoreHeadPose();
            if (_body != null)
            {
                _body.localRotation = _modelRestLocalRotation;
            }
            _wasMicro = false;
        }
    }
}
