#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

using PranaTactics.Match.Phases;
using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Rendering;
using PranaTactics.Unit;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 操作権限を変更せず、撮影カメラだけを攻撃者または敵の目線へ追従させます。
    /// </summary>
    internal sealed class PranamCaptureCamera : IDisposable
    {
        /// <summary>
        /// 実際に画面を描画する専用カメラです。
        /// </summary>
        private readonly Camera _camera;

        /// <summary>
        /// 現在の一人称表示で隠している身体です。
        /// </summary>
        private Renderer[] _hidden = Array.Empty<Renderer>();

        /// <summary>
        /// 変更前の描画設定です。
        /// </summary>
        private bool[] _previous = Array.Empty<bool>();

        /// <summary>
        /// 身体を隠しているユニットです。
        /// </summary>
        private UnitBehavior _viewed;
        private MicroUnitBehavior _attacker;
        private MicroUnitBehavior _enemy;

        /// <summary>
        /// 追加カメラを一定間隔で再取得し、毎フレームの探索を避けます。
        /// </summary>
        private Camera[] _sceneCameras = Array.Empty<Camera>();
        private AudioListener[] _listeners = Array.Empty<AudioListener>();
        private float _nextRefresh;

        /// <summary>
        /// 現在描画中のカメラに対してだけ身体を隠します。
        /// </summary>
        private Camera _bodyHiddenFor;
        private SniperScopeController _scope;
        private bool _isMacroView;

        public Camera Camera => _camera;
        public bool IsEnemyView { get; set; }

        /// <summary>
        /// カメラの描画設定を通常のユニットから複製します。
        /// </summary>
        public PranamCaptureCamera(Camera source, Transform parent)
        {
            var owner = new GameObject("Pranam Capture Camera");
            owner.transform.SetParent(parent);
            _camera = owner.AddComponent<Camera>();
            _camera.CopyFrom(source);
            _camera.targetTexture = null;
            _camera.enabled = true;
            GameplayCameraBackground.Configure(_camera, false);
            UniversalAdditionalCameraData data = owner.AddComponent<UniversalAdditionalCameraData>();
            if (source.TryGetComponent(out UniversalAdditionalCameraData sourceData))
            {
                data.renderPostProcessing = sourceData.renderPostProcessing;
                data.antialiasing = sourceData.antialiasing;
                data.volumeLayerMask = sourceData.volumeLayerMask;
            }
            owner.AddComponent<AudioListener>();
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        /// <summary>
        /// 描画のみを切り替え、視認センサーと攻撃者の照準を維持します。
        /// </summary>
        public void Follow(UnitBehavior attacker, UnitBehavior enemy)
        {
            bool isMacro = MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Macro;
            UnitBehavior target = !isMacro && IsEnemyView && enemy != null && enemy.Status.IsAlive ? enemy : attacker;
            if (target == null)
            {
                return;
            }

            _attacker = attacker?.MicroUnitBehavior;
            _enemy = enemy?.MicroUnitBehavior;
            _attacker?.SetAttackCaptureCamera(_camera, !isMacro && target == attacker);
            _enemy?.SetAttackCaptureCamera(_camera, !isMacro && target == enemy);

            if (_viewed != target)
            {
                RestoreBody();
                _viewed = target;
                _hidden = target.MicroUnitBehavior.GetModel().GetComponentsInChildren<Renderer>(true);
                _previous = new bool[_hidden.Length];
                _scope = target.MicroUnitBehavior.GetComponentInChildren<SniperScopeController>(true);
            }

            Camera source = isMacro ? target.MacroUnitBehavior.UnitCamera : target.MicroUnitBehavior.UnitCamera;
            if (_isMacroView != isMacro)
            {
                _isMacroView = isMacro;
                _camera.CopyFrom(source);
                _camera.targetTexture = null;
                _camera.enabled = true;
                GameplayCameraBackground.Configure(_camera, isMacro);
            }
            _camera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            _camera.fieldOfView = source.fieldOfView;
            _camera.orthographic = source.orthographic;
            _camera.orthographicSize = source.orthographicSize;
            if (Time.unscaledTime >= _nextRefresh)
            {
                _sceneCameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include);
                _listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include);
                _nextRefresh = Time.unscaledTime + 0.25f;
            }

            foreach (Camera camera in _sceneCameras)
            {
                if (camera != null && camera != _camera &&
                    (!isMacro || camera != source) &&
                    (camera.targetTexture == null ||
                        (enemy != null && camera == enemy.TacticalMapUnitBehavior.UnitCamera)))
                {
                    camera.enabled = false;
                }
            }

            if (isMacro)
            {
                source.enabled = true;
            }

            foreach (AudioListener listener in _listeners)
            {
                if (listener != null)
                {
                    listener.enabled = listener.gameObject == _camera.gameObject;
                }
            }
        }

        /// <summary>
        /// 視点切り替え前の身体の描画設定へ戻します。
        /// </summary>
        private void RestoreBody()
        {
            RestoreRendering();
            _hidden = Array.Empty<Renderer>();
            _previous = Array.Empty<bool>();
            _viewed = null;
            _scope = null;
        }

        /// <summary>
        /// 身体の非表示を描画の直前に限定し、戦闘の視認判定へ漏らしません。
        /// </summary>
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            bool isScopeCamera = !IsEnemyView && _scope != null &&
                (camera == _scope.CaptureScopeCamera || camera == _scope.CaptureOutsideBlurCamera);
            if (_bodyHiddenFor != null || (camera != _camera && !isScopeCamera))
            {
                return;
            }

            _bodyHiddenFor = camera;
            for (int i = 0; i < _hidden.Length; i++)
            {
                if (_hidden[i] != null && !UnbraFirstPersonArm.IsViewRenderer(_hidden[i]))
                {
                    _previous[i] = _hidden[i].forceRenderingOff;
                    _hidden[i].forceRenderingOff = true;
                }
            }
        }

        /// <summary>
        /// 描画後に身体を元に戻します。
        /// </summary>
        private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (_bodyHiddenFor == camera)
            {
                RestoreRendering();
            }
        }

        /// <summary>
        /// 描画前の状態を復元し、次のフレームの視認判定を妨げません。
        /// </summary>
        private void RestoreRendering()
        {
            if (_bodyHiddenFor == null)
            {
                return;
            }
            for (int i = 0; i < _hidden.Length; i++)
            {
                if (_hidden[i] != null && !UnbraFirstPersonArm.IsViewRenderer(_hidden[i]))
                {
                    _hidden[i].forceRenderingOff = _previous[i];
                }
            }

            _bodyHiddenFor = null;
        }

        /// <summary>
        /// 試行終了時に身体の表示と撮影カメラを片付けます。
        /// </summary>
        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            _attacker?.SetAttackCaptureCamera(null, false);
            _enemy?.SetAttackCaptureCamera(null, false);
            RestoreBody();
            if (_camera != null)
            {
                UnityEngine.Object.Destroy(_camera.gameObject);
            }
        }
    }
}
#endif
