using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// ロビーのプレイヤーモデルを透過画像へ描画し、表示領域から始まる左右ドラッグで回転します。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RawImage))]
    public sealed class LobbyUnitModelPreview : MonoBehaviour, IUiPresentationRefresh
    {
        [SerializeField]
        private GameObject _initialPrefab;
        [Range(0.0f, 360.0f)]
        [SerializeField]
        private float _initialYaw = 180.0f;
        [Min(0.01f)]
        [SerializeField]
        private float _rotationSensitivity = 0.35f;
        [Range(1.0f, 1.5f)]
        [SerializeField]
        private float _framingPadding = 1.12f;
        [Min(0.01f)]
        [SerializeField]
        private float _displayScale = 1.3f;
        [Range(0, 31)]
        [SerializeField]
        private int _previewLayer = 31;

        private readonly List<RaycastResult> _hits = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private RawImage _display;
        private GameObject _sourcePrefab;
        private GameObject _stage;
        private Transform _pivot;
        private Camera _camera;
        private RenderTexture _texture;
        private float _modelRadius;
        private float _yaw;
        private float _lastPointerX;
        private bool _isDragging;
        private bool _canInteract;
        private bool _isVisible = true;
        private bool _isDirty;
        private bool _refreshPending;

        /// <summary>
        /// 共通の画面復元処理から、照明を含む描画の更新を受け付けます。
        /// </summary>
        void IUiPresentationRefresh.RefreshPresentation()
        {
            RenderPreview(true);
        }

        /// <summary>
        /// シーン編集時にも保存済みのモデルを表示します。
        /// </summary>
        private void OnEnable()
        {
            _display = GetComponent<RawImage>();
            SetModel(_sourcePrefab != null ? _sourcePrefab : _initialPrefab);
        }

        /// <summary>
        /// Inspectorの変更を安全な描画更新へ予約します。
        /// </summary>
        private void OnValidate()
        {
            _refreshPending = true;
        }

        /// <summary>
        /// 同じPrefabは再生成せず、プレイヤーが変わった場合だけ表示と向きを初期化します。
        /// </summary>
        public void SetModel(GameObject prefab)
        {
            if (_sourcePrefab == prefab && _stage != null)
            {
                return;
            }

            ReleasePresentation();
            _sourcePrefab = prefab;
            if (prefab == null || !isActiveAndEnabled)
            {
                return;
            }

            _display = GetComponent<RawImage>();
            CreateStage();
            CreateModel(prefab);
            _stage.SetActive(_isVisible);
            _isDirty = true;
        }

        /// <summary>
        /// オンライン画面・別シーン・設定表示中の描画とドラッグを制限します。
        /// </summary>
        public void SetPresentationActive(bool visible, bool canInteract)
        {
            _isVisible = visible;
            _canInteract = visible && canInteract;
            if (!_canInteract)
            {
                _isDragging = false;
            }

            if (_stage != null && _stage.activeSelf != visible)
            {
                _stage.SetActive(visible);
                _isDirty = visible;
            }
        }

        /// <summary>
        /// モデル・専用ライト・無効化された手動描画カメラを非保存の階層にまとめます。
        /// </summary>
        private void CreateStage()
        {
            _stage = new GameObject("Lobby Player Preview Stage");
            _stage.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(_stage, gameObject.scene);
            _stage.SetActive(false);
            _stage.transform.position = new Vector3(10000.0f, 10000.0f, 10000.0f);
            _pivot = new GameObject("Model Rotation").transform;
            _pivot.SetParent(_stage.transform, false);
            var cameraObject = new GameObject("Model Camera", typeof(Camera));
            cameraObject.transform.SetParent(_stage.transform, false);
            cameraObject.transform.localPosition = new Vector3(0.0f, 1.0f, -5.0f);
            _camera = cameraObject.GetComponent<Camera>();
            _camera.enabled = false;
            _camera.orthographic = true;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.clear;
            _camera.cullingMask = 1 << _previewLayer;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 20.0f;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            AddLight("Key Light", new Vector3(25.0f, -30.0f, 0.0f), 1.4f, new Color(0.88f, 0.94f, 1.0f));
            AddLight("Fill Light", new Vector3(10.0f, 145.0f, 0.0f), 0.9f, new Color(0.65f, 0.88f, 0.94f));
        }

        /// <summary>
        /// ゲーム用挙動と物理を停止し、モデルの実寸に合わせて中央へ収めます。
        /// </summary>
        private void CreateModel(GameObject prefab)
        {
            GameObject model = Instantiate(prefab, _pivot, false);
            model.name = "Player Unit Model";
            foreach (Behaviour behaviour in model.GetComponentsInChildren<Behaviour>(true))
            {
                behaviour.enabled = false;
            }

            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            foreach (Rigidbody body in model.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.detectCollisions = false;
            }

            foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = _previewLayer;
            }

            model.transform.localPosition = Vector3.zero;
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            Bounds bounds = new(Vector3.zero, Vector3.one);
            bool hasBounds = false;
            foreach (Renderer renderer in renderers)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            float scale = 2.0f / Mathf.Max(0.01f, bounds.size.y);
            model.transform.localScale *= scale;
            Vector3 center = _pivot.InverseTransformPoint(bounds.center);
            model.transform.localPosition = new Vector3(-center.x, -center.y + bounds.size.y * 0.5f, -center.z) * scale;
            _modelRadius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude * scale;
            _yaw = _initialYaw;
            _pivot.localRotation = Quaternion.Euler(0.0f, _yaw, 0.0f);
        }

        /// <summary>
        /// モデル専用レイヤーだけを照らすライトを追加します。
        /// </summary>
        private void AddLight(string objectName, Vector3 angles, float intensity, Color color)
        {
            var lightObject = new GameObject(objectName, typeof(Light));
            lightObject.transform.SetParent(_stage.transform, false);
            lightObject.transform.localRotation = Quaternion.Euler(angles);
            Light light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.cullingMask = 1 << _previewLayer;
            light.shadows = LightShadows.None;
        }

        /// <summary>
        /// 表示領域や回転が変わったフレームだけ、画面解像度に合わせたモデル画像を描画します。
        /// </summary>
        private void LateUpdate()
        {
            RenderPreview();
        }

        /// <summary>
        /// 編集時の描画検証からも、保留中の変更と表示領域に合わせて画像を更新します。
        /// </summary>
        /// <param name="forceRefresh">
        /// 照明の復元など、モデルの姿勢以外の変更でも再描画する場合は<c>true</c>です。
        /// </param>
        public void RenderPreview(bool forceRefresh = false)
        {
            _isDirty |= forceRefresh;
            if (_refreshPending)
            {
                _refreshPending = false;
                GameObject prefab = _sourcePrefab != null ? _sourcePrefab : _initialPrefab;
                ReleasePresentation();
                SetModel(prefab);
            }

            if (!_isVisible || _stage == null || _display == null || !_display.gameObject.activeInHierarchy)
            {
                return;
            }

            UpdateRotation();
            UpdateTexture();
            if (!_isDirty || _texture == null)
            {
                return;
            }

            _camera.aspect = (float)_texture.width / _texture.height;
            _camera.orthographicSize = Mathf.Max(1.0f, _modelRadius / _camera.aspect) * _framingPadding /
                Mathf.Max(0.01f, _displayScale);
            _camera.transform.localPosition = new Vector3(0.0f, _camera.orthographicSize, -5.0f);
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                RenderPipeline.SubmitRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = _texture });
            }
            else
            {
                _camera.targetTexture = _texture;
                _camera.Render();
                _camera.targetTexture = null;
            }

            _isDirty = false;
        }

        /// <summary>
        /// 他のアプリへ切り替えた時点で押下を解除し、復帰時の回転の飛びを防ぎます。
        /// </summary>
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                _isDragging = false;
            }
        }

        /// <summary>
        /// 最前面のモデル領域で押した場合だけ回転を開始し、解放やフォーカス喪失で終了します。
        /// </summary>
        private void UpdateRotation()
        {
            if (!Application.isPlaying || !_canInteract || !Application.isFocused)
            {
                _isDragging = false;
                return;
            }

            Vector2 pointer = Input.mousePosition;
            if (Input.GetMouseButtonDown(0) && IsPointerOverModel(pointer))
            {
                _isDragging = true;
                _lastPointerX = pointer.x;
            }

            if (!_isDragging)
            {
                return;
            }

            if (!Input.GetMouseButton(0))
            {
                _isDragging = false;
                return;
            }

            Canvas canvas = _display.canvas;
            float scale = canvas != null ? canvas.scaleFactor : 1.0f;
            RotateModel((pointer.x - _lastPointerX) / Mathf.Max(0.01f, scale));
            _lastPointerX = pointer.x;
        }

        /// <summary>
        /// 基準解像度での横移動量を回転へ変換し、上下方向へ傾けず一周を循環します。
        /// </summary>
        private void RotateModel(float horizontalDistance)
        {
            _yaw = Mathf.Repeat(_yaw - horizontalDistance * _rotationSensitivity, 360.0f);
            _pivot.localRotation = Quaternion.Euler(0.0f, _yaw, 0.0f);
            _isDirty = true;
        }

        /// <summary>
        /// 設定などの上にあるUIを貫通してドラッグを開始しないよう判定します。
        /// </summary>
        private bool IsPointerOverModel(Vector2 pointer)
        {
            if (EventSystem.current == null)
            {
                return false;
            }

            _hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pointer }, _hits);
            return _hits.Count > 0 && _hits[0].gameObject == gameObject;
        }

        /// <summary>
        /// 実際の表示ピクセルに合わせて描画先を更新し、縦横比の違いによるぼやけを防ぎます。
        /// </summary>
        private void UpdateTexture()
        {
            _display.rectTransform.GetWorldCorners(_corners);
            Canvas canvas = _display.canvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 lower = RectTransformUtility.WorldToScreenPoint(camera, _corners[0]);
            Vector2 upper = RectTransformUtility.WorldToScreenPoint(camera, _corners[2]);
            int width = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(upper.x - lower.x)), 64, 2048);
            int height = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(upper.y - lower.y)), 64, 2048);
            if (_texture != null && _texture.width == width && _texture.height == height)
            {
                return;
            }

            ReleaseTexture();
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Lobby Player Model Texture",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 1
            };
            _texture.Create();
            _display.texture = _texture;
            _display.enabled = true;
            _isDirty = true;
        }

        /// <summary>
        /// シーン切り替え時や再読み込み時に生成物を残さず解放します。
        /// </summary>
        private void OnDisable()
        {
            ReleasePresentation();
        }

        /// <summary>
        /// 旧モデルを即座に描画対象から外し、カメラとテクスチャを破棄します。
        /// </summary>
        private void ReleasePresentation()
        {
            _isDragging = false;
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }

            if (_stage != null)
            {
                _stage.SetActive(false);
                ReleaseObject(_stage);
            }

            _stage = null;
            _camera = null;
            _pivot = null;
            ReleaseTexture();
        }

        /// <summary>
        /// 表示参照を解除してからGPUの描画先を解放します。
        /// </summary>
        private void ReleaseTexture()
        {
            if (_display != null)
            {
                _display.texture = null;
                _display.enabled = false;
            }

            if (_texture != null)
            {
                _texture.Release();
                ReleaseObject(_texture);
                _texture = null;
            }
        }

        /// <summary>
        /// 編集時と実行時それぞれのライフサイクルに合わせて生成物を破棄します。
        /// </summary>
        private static void ReleaseObject(Object instance)
        {
            if (Application.isPlaying)
            {
                Destroy(instance);
            }
            else
            {
                DestroyImmediate(instance);
            }
        }
    }
}
