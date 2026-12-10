using UnityEngine;
using UnityEngine.Rendering.Universal;

using PranaTactics.Match.Phases;
using PranaTactics.Rendering;
using PranaTactics.Unit;
using PranaTactics.Unit.Presentation;

namespace PranaTactics.Validation
{
    /// <summary>
    /// 移動確認用のミクロモデルを外側から追従して表示します。
    /// </summary>
    [DefaultExecutionOrder(31000)]
    [DisallowMultipleComponent]
    public sealed class MovementPreviewCamera : MonoBehaviour
    {
        /// <summary>
        /// 通常ゲームの移動処理を実行する追従対象です。
        /// </summary>
        private MicroUnitBehavior _target;
        private Camera _camera;
        private AudioListener _listener;
        /// <summary>
        /// ローカルプレイヤーの一人称用非表示設定を確認画面で解除する描画対象です。
        /// </summary>
        private Renderer[] _bodyRenderers;
        private float _yaw = 180.0f;
        private float _pitch = 15.0f;
        private float _distance = 8.0f;
        private float _travelYaw;
        private Vector3 _previousPosition;

        public bool IsFirstPerson { get; set; }
        public bool SupportsDirectionalPreview =>
            _target != null && _target.TryGetComponent(out MicroUnitFacingView facing) && facing.UsesDirectionalLocomotion;

        /// <summary>
        /// 経路の最初の移動方向を視点の基準にします。
        /// </summary>
        public void BeginRoute(Vector3 destination)
        {
            _previousPosition = _target.transform.position;
            Vector3 direction = destination - _previousPosition;
            _travelYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            if (SupportsDirectionalPreview)
            {
                SetRelativeHeading(0.0f);
            }
        }

        /// <summary>
        /// 直近の進行方向を基準に視点を回し、移動方向の差を確認します。
        /// </summary>
        public void SetRelativeHeading(float yawOffset)
        {
            _yaw = _travelYaw + yawOffset;
        }

        /// <summary>
        /// 確認対象のカメラ設定と身体メッシュを取得します。
        /// </summary>
        public void Bind(MicroUnitBehavior target)
        {
            _target = target;
            IsFirstPerson = false;
            _previousPosition = target.transform.position;
            if (_camera == null)
            {
                _camera = gameObject.AddComponent<Camera>();
                gameObject.AddComponent<UniversalAdditionalCameraData>();
                _listener = gameObject.AddComponent<AudioListener>();
            }
            _camera.CopyFrom(target.UnitCamera);
            _camera.targetTexture = null;
            _camera.nearClipPlane = 0.1f;
            _camera.fieldOfView = 50.0f;
            GameplayCameraBackground.Configure(_camera, false);
            _bodyRenderers = target.Model.GetComponentsInChildren<Renderer>(true);
            target.GetComponent<MicroUnitFacingView>()?.SetViewCamera(_camera);
        }

        /// <summary>
        /// 右ドラッグで回り込み、ホイールで距離を変更して移動後の身体へ追従します。
        /// </summary>
        private void LateUpdate()
        {
            if (_camera == null)
            {
                return;
            }
            bool isMicro = _target != null && MatchPhaseManager.Instance != null &&
                MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
            _camera.enabled = isMicro;
            _listener.enabled = isMicro;
            if (!isMicro)
            {
                return;
            }

            _target.SwitchCamera(false);
            Vector3 displacement = _target.transform.position - _previousPosition;
            _previousPosition = _target.transform.position;
            displacement.y = 0.0f;
            if (displacement.sqrMagnitude > 0.0001f)
            {
                _travelYaw = Mathf.Atan2(displacement.x, displacement.z) * Mathf.Rad2Deg;
            }
            foreach (Renderer body in _bodyRenderers)
            {
                if (body != null)
                {
                    body.enabled = !IsFirstPerson;
                }
            }
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * 3.0f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 3.0f, -10.0f, 80.0f);
            }
            _distance = Mathf.Clamp(_distance - Input.mouseScrollDelta.y, 3.0f, 35.0f);
            Vector3 focus = _target.transform.position + Vector3.up * 1.3f;
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0.0f);
            Vector3 position = IsFirstPerson
                ? _target.UnitCamera.transform.position
                : focus - rotation * Vector3.forward * _distance;
            transform.SetPositionAndRotation(position, rotation);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
