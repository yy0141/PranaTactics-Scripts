using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 本人のカメラに、攻撃に使う腕と手だけを描画します。
    /// </summary>
    internal sealed class UnbraFirstPersonArm : IDisposable
    {
        private static readonly HashSet<Renderer> s_viewRenderers = new();
        private readonly MicroUnitBehavior _unit;
        private readonly SkinnedMeshRenderer _body;
        private readonly SkinnedMeshRenderer _arm;
        private readonly Func<bool> _isActive;
        private readonly Action<Camera> _renderPose;
        private Camera _renderingCamera;

        /// <summary>
        /// 腕のメッシュを全身と同じボーンで動かし、カメラごとに描画を切り替えます。
        /// </summary>
        private UnbraFirstPersonArm(MicroUnitBehavior unit, SkinnedMeshRenderer body, Mesh mesh, Func<bool> isActive, Action<Camera> renderPose)
        {
            _unit = unit;
            _body = body;
            _isActive = isActive;
            _renderPose = renderPose;
            var instance = new GameObject("Unbra First Person Arm");
            int bodyLayer = body.gameObject.layer;
            int unitLayer = LayerMask.NameToLayer("Unit");
            instance.layer = (unit.UnitCamera.cullingMask & (1 << bodyLayer)) == 0 && unitLayer >= 0
                ? unitLayer
                : bodyLayer;
            instance.transform.SetParent(body.transform, false);
            _arm = instance.AddComponent<SkinnedMeshRenderer>();
            _arm.sharedMesh = mesh;
            _arm.sharedMaterials = body.sharedMaterials;
            _arm.bones = body.bones;
            _arm.rootBone = body.rootBone;
            _arm.updateWhenOffscreen = true;
            _arm.shadowCastingMode = ShadowCastingMode.Off;
            _arm.forceRenderingOff = true;
            s_viewRenderers.Add(_arm);
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        /// <summary>
        /// 操作中の本人について、使用する腕の表示を準備します。
        /// </summary>
        public static UnbraFirstPersonArm Create(UnitBehavior unit, bool isMain, Func<bool> isActive, Action<Camera> renderPose)
        {
            MicroUnitBehavior micro = unit?.MicroUnitBehavior;
            if (micro == null || micro.UnitCamera == null || micro.Model == null ||
                (!micro.HasAttackCaptureCamera && (UnitManager.Instance == null || unit.PlayerId != UnitManager.Instance.ControlledUnitId)))
            {
                return null;
            }
            Mesh mesh = AttackerArmMeshes.Load(unit.Status?.UnitName, isMain);
            SkinnedMeshRenderer skin = AttackerArmMeshes.FindBody(micro.Model);
            return mesh != null && skin != null
                ? new UnbraFirstPersonArm(micro, skin, mesh, isActive, renderPose)
                : null;
        }

        /// <summary>
        /// 全身を隠す対象から、攻撃時に個別描画する腕を除外します。
        /// </summary>
        internal static bool IsViewRenderer(Renderer renderer)
        {
            return s_viewRenderers.Contains(renderer);
        }

        /// <summary>
        /// 攻撃中かつ全身が本人から隠れているときだけ、本人のカメラへ腕を表示します。
        /// </summary>
        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_arm != null && _unit != null && _renderingCamera == null &&
                (camera == _unit.ActiveAttackCaptureCamera || (camera == _unit.UnitCamera && _body != null && !_body.enabled)) &&
                _isActive())
            {
                _renderingCamera = camera;
                _arm.forceRenderingOff = false;
                _renderPose(camera);
            }
        }

        /// <summary>
        /// 次のカメラへ腕の表示を持ち越さないようにします。
        /// </summary>
        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (_renderingCamera != camera)
            {
                return;
            }
            _renderingCamera = null;
            if (_arm != null)
            {
                _arm.forceRenderingOff = true;
            }
            _renderPose(null);
        }

        /// <summary>
        /// 描画イベントの購読と腕の表示を終了します。
        /// </summary>
        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            s_viewRenderers.Remove(_arm);
            if (_arm != null)
            {
                _arm.forceRenderingOff = true;
                UnityEngine.Object.Destroy(_arm.gameObject);
            }
        }
    }
}
