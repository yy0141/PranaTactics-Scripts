using System;
using System.Threading.Tasks;
using UnityEngine;

using PranaTactics.Unit;
using PranaTactics.Unit.Presentation;
using PranaTactics.Validation;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実移動中の身体方向と、頭だけの視点追従・回転制限を確認します。
    /// </summary>
    internal static class MicroUnitFacingValidation
    {
        /// <summary>
        /// 身体の正面が実移動に沿い、照準を持つ論理ユニットは回転していないことを確認します。
        /// </summary>
        internal static void CheckMovement(MicroUnitBehavior micro, Vector3 start, Quaternion aimRotation)
        {
            Vector3 displacement = micro.transform.position - start;
            displacement.y = 0.0f;
            if (Vector3.Angle(micro.Model.transform.forward, displacement) > 3.0f ||
                Quaternion.Angle(micro.transform.rotation, aimRotation) > 0.1f)
            {
                throw new InvalidOperationException("身体の移動方向への追従、または照準の独立性が不正です。");
            }
        }

        /// <summary>
        /// Animatorを一時停止し、視点変更が頭だけへ反映され、補正が累積しないことを確認します。
        /// </summary>
        internal static async Task CheckHeadAsync(MicroUnitBehavior micro)
        {
            MicroUnitFacingView facing = micro.GetComponent<MicroUnitFacingView>();
            Transform head = null;
            foreach (Transform bone in micro.Model.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Head")
                {
                    head = bone;
                    break;
                }
            }
            if (facing == null || head == null)
            {
                throw new InvalidOperationException("頭ボーンまたは身体方向コンポーネントがありません。");
            }
            Animator animator = micro.Model.GetComponentInChildren<Animator>();
            bool wasAnimating = animator.enabled;
            var cameraObject = new GameObject("Facing Validation Camera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            Quaternion body = micro.Model.transform.rotation;
            Quaternion aim = micro.transform.rotation;
            float yaw = body.eulerAngles.y;
            try
            {
                animator.enabled = false;
                camera.transform.rotation = Quaternion.Euler(0.0f, yaw, 0.0f);
                facing.SetViewCamera(camera);
                await Task.Delay(700);
                await Awaitable.EndOfFrameAsync();
                Quaternion neutralHead = head.rotation;
                camera.transform.rotation = Quaternion.Euler(20.0f, yaw + 35.0f, 0.0f);
                await Task.Delay(400);
                await Awaitable.EndOfFrameAsync();
                CheckHeadRotation(head, neutralHead, body, 20.0f, 35.0f);
                camera.transform.rotation = Quaternion.Euler(80.0f, yaw + 170.0f, 0.0f);
                await Task.Delay(700);
                await Awaitable.EndOfFrameAsync();
                CheckHeadRotation(head, neutralHead, body, 45.0f, 80.0f);
                Quaternion correctedHead = head.rotation;
                await Task.Delay(400);
                await Awaitable.EndOfFrameAsync();
                if (Quaternion.Angle(correctedHead, head.rotation) > 0.1f ||
                    Quaternion.Angle(body, micro.Model.transform.rotation) > 0.1f ||
                    Quaternion.Angle(aim, micro.transform.rotation) > 0.1f)
                {
                    throw new InvalidOperationException("視点変更で身体・照準が回転したか、頭補正が累積しました。");
                }
            }
            finally
            {
                animator.enabled = wasAnimating;
                MovementPreviewCamera preview = UnityEngine.Object.FindAnyObjectByType<MovementPreviewCamera>();
                facing.SetViewCamera(preview != null ? preview.GetComponent<Camera>() : null);
                UnityEngine.Object.Destroy(cameraObject);
            }
        }

        /// <summary>
        /// 頭のアニメーション姿勢に、期待した視点方向だけが加算されたことを確認します。
        /// </summary>
        private static void CheckHeadRotation(Transform head, Quaternion neutral, Quaternion body, float pitch, float yaw)
        {
            Quaternion expected = body * Quaternion.Euler(pitch, yaw, 0.0f) * Quaternion.Inverse(body) * neutral;
            if (Quaternion.Angle(expected, head.rotation) > 2.0f)
            {
                throw new InvalidOperationException($"頭の視点追従が不正です。角度差: {Quaternion.Angle(expected, head.rotation):0.00}");
            }
        }
    }
}
