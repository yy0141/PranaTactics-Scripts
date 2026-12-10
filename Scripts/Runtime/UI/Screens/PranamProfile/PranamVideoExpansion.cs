using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 再生中の動画を中央へ拡大し、周囲のぼかしと背面入力の停止を管理します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamVideoExpansion : MonoBehaviour
    {
        /// <summary>
        /// ヘッダーと通常画面より前面に表示する描画順です。
        /// </summary>
        private const int k_OverlaySortingOrder = 500;

        /// <summary>
        /// 再生状態とテクスチャを共有する通常サイズの動画です。
        /// </summary>
        [SerializeField]
        private RawImage _image;

        /// <summary>
        /// 拡大開始時の操作可否を確認する画面です。
        /// </summary>
        [SerializeField]
        private PranamProfileView _view;

        /// <summary>
        /// 背景だけに適用するぼかしシェーダーです。
        /// </summary>
        [SerializeField]
        private Shader _blurShader;

        /// <summary>
        /// 画面内に収まる最大サイズに対する表示比率です。
        /// </summary>
        [Range(0.1f, 1.0f)]
        [SerializeField]
        private float _expandedScale = 0.75f;

        /// <summary>
        /// 画面の画素を基準とする背景ぼかしの広がりです。
        /// </summary>
        [Range(0.0f, 32.0f)]
        [SerializeField]
        private float _blurRadius = 6.0f;

        /// <summary>
        /// 拡大と縮小にかける秒数です。0で即時に切り替えます。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _animationDuration = 0.15f;

        /// <summary>
        /// ヘッダーを含め、別シーンの入力だけを一時停止します。
        /// </summary>
        private readonly UiScreenSuspension _suspension = new(UiSuspensionMode.InputOnly, false);

        /// <summary>
        /// 通常動画の四隅を取得する再利用バッファです。
        /// </summary>
        private readonly Vector3[] _corners = new Vector3[4];

        /// <summary>
        /// 表示位置の基準となるルートCanvasです。
        /// </summary>
        private Canvas _canvas;

        /// <summary>
        /// 自画面で一時停止する入力コンポーネントです。
        /// </summary>
        private GraphicRaycaster[] _raycasters;

        /// <summary>
        /// 自画面の入力コンポーネントの停止前状態です。
        /// </summary>
        private bool[] _raycasterStates;

        /// <summary>
        /// 通常表示の拡大アイコンです。
        /// </summary>
        private PranamVideoExpandIcon _expandIcon;

        /// <summary>
        /// 拡大表示の縮小アイコンです。
        /// </summary>
        private PranamVideoExpandIcon _collapseIcon;

        /// <summary>
        /// 背景と拡大動画をまとめる最前面の表示領域です。
        /// </summary>
        private RectTransform _overlay;

        /// <summary>
        /// ぼかした背景を表示する画像です。
        /// </summary>
        private RawImage _background;

        /// <summary>
        /// 同じ再生テクスチャを表示する拡大動画です。
        /// </summary>
        private RawImage _expandedImage;

        /// <summary>
        /// 取得した背景とGPUリソースの所有者です。
        /// </summary>
        private PranamVideoBackdrop _backdrop;

        /// <summary>
        /// フレーム終了を待機している拡大開始処理です。
        /// </summary>
        private Coroutine _captureRoutine;

        /// <summary>
        /// 背面入力を停止している状態です。
        /// </summary>
        private bool _isBlockingInput;

        /// <summary>
        /// アニメーションが向かう拡大状態です。
        /// </summary>
        private bool _isExpanding;

        /// <summary>
        /// 通常表示から拡大表示への進行度です。
        /// </summary>
        private float _progress;

        /// <summary>
        /// 入力を再開できる最初のフレームを判定する終了フレームです。
        /// </summary>
        private int _releaseFrame = -1;

        /// <summary>
        /// 前回適用したぼかし半径です。
        /// </summary>
        private float _lastBlurRadius = float.NaN;

        public bool IsBlockingInput => _isBlockingInput;

        private bool HasVideo => _image != null && _image.enabled && _image.texture != null;

        private Camera EventCamera => _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;

        /// <summary>
        /// Inspector参照を検証し、再生処理とは独立した表示領域を準備します。
        /// </summary>
        private void Start()
        {
            if (_image == null || _view == null || _blurShader == null || !_blurShader.isSupported)
            {
                Debug.LogError("兵装動画の拡大表示に必要な画像、画面、ぼかしシェーダーを確認してください。", this);
                enabled = false;
                return;
            }

            Canvas parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas == null)
            {
                Debug.LogError("兵装動画の拡大表示にはCanvasが必要です。", this);
                enabled = false;
                return;
            }

            _canvas = parentCanvas.rootCanvas;
            _expandIcon = CreateIcon(_image.rectTransform, false);
            _expandIcon.gameObject.SetActive(false);
            CreateOverlay();
        }

        /// <summary>
        /// 入力と再生状態を確認し、停止時間に依存しないアニメーションを進めます。
        /// </summary>
        private void Update()
        {
            if (_canvas == null)
            {
                return;
            }

            if (_releaseFrame >= 0 && Time.frameCount > _releaseFrame && !Input.GetMouseButton(0))
            {
                RestoreInput();
            }

            _expandIcon.gameObject.SetActive(HasVideo && !_isBlockingInput);
            if (_isBlockingInput && (!HasVideo || UiSceneNavigation.IsChanging))
            {
                ResetPresentation();
                return;
            }

            HandlePointerInput();
            if (_backdrop != null)
            {
                AnimatePresentation();
            }
        }

        /// <summary>
        /// 動画右下のアイコン、拡大動画の外側およびEscキーを処理します。
        /// </summary>
        private void HandlePointerInput()
        {
            if (!Application.isFocused || UiSceneNavigation.IsChanging || _captureRoutine != null || _releaseFrame >= 0)
            {
                return;
            }

            if (_isBlockingInput)
            {
                if (Input.GetKeyDown(KeyCode.Escape) ||
                    (Input.GetMouseButtonDown(0) &&
                     (ContainsPointer(_collapseIcon.rectTransform) || !ContainsPointer(_expandedImage.rectTransform))))
                {
                    _isExpanding = false;
                }
            }
            else if (HasVideo && _view.CanInteract && Input.GetMouseButtonDown(0) && ContainsPointer(_expandIcon.rectTransform))
            {
                SuspendInput();
                _captureRoutine = StartCoroutine(CaptureAndExpand());
            }
        }

        /// <summary>
        /// 入力停止後の画面を一度だけ取得し、同じ動画テクスチャの拡大表示を開始します。
        /// </summary>
        private IEnumerator CaptureAndExpand()
        {
            yield return new WaitForEndOfFrame();
            _captureRoutine = null;
            if (!HasVideo || !isActiveAndEnabled)
            {
                ResetPresentation();
                yield break;
            }

            try
            {
                _backdrop = new PranamVideoBackdrop(_blurShader);
                _expandedImage.texture = _image.texture;
                _overlay.SetAsLastSibling();
                _overlay.gameObject.SetActive(true);
                _expandIcon.gameObject.SetActive(false);
                _progress = 0.0f;
                _lastBlurRadius = float.NaN;
                _isExpanding = true;
                ApplyPresentation();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                ResetPresentation();
            }
        }

        /// <summary>
        /// 同じ画面のレイキャストと別シーンの入力を停止します。
        /// </summary>
        private void SuspendInput()
        {
            _isBlockingInput = true;
            _raycasters = _canvas.GetComponentsInChildren<GraphicRaycaster>(true);
            _raycasterStates = new bool[_raycasters.Length];
            for (int index = 0; index < _raycasters.Length; index++)
            {
                _raycasterStates[index] = _raycasters[index].enabled;
                _raycasters[index].enabled = false;
            }

            _suspension.Suspend(gameObject.scene);
        }

        /// <summary>
        /// 最後のクリックが背面へ到達しないタイミングで元の入力状態へ戻します。
        /// </summary>
        private void RestoreInput()
        {
            if (_raycasters != null)
            {
                for (int index = 0; index < _raycasters.Length; index++)
                {
                    if (_raycasters[index] != null)
                    {
                        _raycasters[index].enabled = _raycasterStates[index];
                    }
                }
            }

            _raycasters = null;
            _raycasterStates = null;
            _suspension.Resume();
            _isBlockingInput = false;
            _releaseFrame = -1;
        }

        /// <summary>
        /// 開閉の途中で縮小を要求されても現在位置から滑らかに戻します。
        /// </summary>
        private void AnimatePresentation()
        {
            float step = _animationDuration > 0.0f ? Time.unscaledDeltaTime / _animationDuration : 1.0f;
            _progress = Mathf.MoveTowards(_progress, _isExpanding ? 1.0f : 0.0f, step);
            ApplyPresentation();
            if (!_isExpanding && _progress <= 0.0f)
            {
                ResetPresentation();
            }
        }

        /// <summary>
        /// 縦横比を保ったサイズ、画面中央への移動および周囲のぼかしを反映します。
        /// </summary>
        private void ApplyPresentation()
        {
            float eased = Mathf.SmoothStep(0.0f, 1.0f, _progress);
            _image.rectTransform.GetWorldCorners(_corners);
            Vector2 bottomLeft = _overlay.InverseTransformPoint(_corners[0]);
            Vector2 topRight = _overlay.InverseTransformPoint(_corners[2]);
            Vector2 initialSize = topRight - bottomLeft;
            Rect available = _overlay.rect;
            float aspect = _image.texture.width / (float)Mathf.Max(1, _image.texture.height);
            Vector2 expandedSize = CalculateExpandedSize(available.size, aspect, _expandedScale);
            RectTransform videoRect = _expandedImage.rectTransform;
            videoRect.sizeDelta = Vector2.Lerp(initialSize, expandedSize, eased);
            videoRect.localPosition = Vector2.Lerp((bottomLeft + topRight) * 0.5f, available.center, eased);
            _expandedImage.texture = _image.texture;
            float radius = Mathf.Clamp(_blurRadius, 0.0f, 32.0f) * eased;
            if (float.IsNaN(_lastBlurRadius) || !Mathf.Approximately(radius, _lastBlurRadius))
            {
                _background.texture = _backdrop.Apply(radius);
                _lastBlurRadius = radius;
            }

            _background.color = new Color(1.0f, 1.0f, 1.0f, eased);
        }

        /// <summary>
        /// 動画の縦横比を保ち、画面内に収まる最大サイズへ指定比率を適用します。
        /// </summary>
        /// <param name="availableSize">
        /// Canvas座標での画面サイズです。
        /// </param>
        /// <param name="aspect">
        /// 動画の幅を高さで割った縦横比です。
        /// </param>
        /// <param name="scale">
        /// 画面内の最大サイズに適用する比率です。
        /// </param>
        internal static Vector2 CalculateExpandedSize(Vector2 availableSize, float aspect, float scale)
        {
            float height = Mathf.Min(availableSize.y, availableSize.x / aspect) * Mathf.Clamp(scale, 0.1f, 1.0f);
            return new Vector2(height * aspect, height);
        }

        /// <summary>
        /// Canvas座標でクリック対象の内側か確認します。
        /// </summary>
        private bool ContainsPointer(RectTransform rect)
        {
            return RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, EventCamera);
        }

        /// <summary>
        /// 再生テクスチャを共有する動画と背景を最前面へ配置します。
        /// </summary>
        private void CreateOverlay()
        {
            _overlay = new GameObject("Expanded Video Overlay", typeof(RectTransform)).GetComponent<RectTransform>();
            _overlay.SetParent(_canvas.transform, false);
            _overlay.gameObject.layer = _canvas.gameObject.layer;
            Canvas overlayCanvas = _overlay.gameObject.AddComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = Mathf.Max(k_OverlaySortingOrder, _canvas.sortingOrder + 1);
            _overlay.anchorMin = Vector2.zero;
            _overlay.anchorMax = Vector2.one;
            _overlay.offsetMin = Vector2.zero;
            _overlay.offsetMax = Vector2.zero;
            _background = CreateImage("Blurred Surroundings", _overlay);
            _background.rectTransform.anchorMin = Vector2.zero;
            _background.rectTransform.anchorMax = Vector2.one;
            _background.rectTransform.offsetMin = Vector2.zero;
            _background.rectTransform.offsetMax = Vector2.zero;
            _expandedImage = CreateImage("Expanded Video", _overlay);
            _collapseIcon = CreateIcon(_expandedImage.rectTransform, true);
            _overlay.gameObject.SetActive(false);
        }

        /// <summary>
        /// 入力処理から独立した表示画像を生成します。
        /// </summary>
        private static RawImage CreateImage(string objectName, RectTransform parent)
        {
            var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            imageObject.transform.SetParent(parent, false);
            imageObject.layer = parent.gameObject.layer;
            RawImage image = imageObject.GetComponent<RawImage>();
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// 動画の実際の表示領域の右下に操作アイコンを配置します。
        /// </summary>
        private static PranamVideoExpandIcon CreateIcon(RectTransform parent, bool isExpanded)
        {
            var iconObject = new GameObject("Video Size Toggle", typeof(RectTransform), typeof(CanvasRenderer), typeof(PranamVideoExpandIcon));
            iconObject.transform.SetParent(parent, false);
            iconObject.layer = parent.gameObject.layer;
            PranamVideoExpandIcon icon = iconObject.GetComponent<PranamVideoExpandIcon>();
            RectTransform rect = icon.rectTransform;
            rect.anchorMin = new Vector2(1.0f, 0.0f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(1.0f, 0.0f);
            rect.anchoredPosition = new Vector2(-8.0f, 8.0f);
            rect.sizeDelta = new Vector2(40.0f, 40.0f);
            icon.raycastTarget = false;
            icon.SetExpanded(isExpanded);
            return icon;
        }

        /// <summary>
        /// 動画切り替え、再生失敗または縮小完了時に表示とGPUリソースを片付けます。
        /// </summary>
        private void ResetPresentation()
        {
            if (_captureRoutine != null)
            {
                StopCoroutine(_captureRoutine);
                _captureRoutine = null;
            }

            if (_overlay != null)
            {
                _overlay.gameObject.SetActive(false);
                _expandedImage.texture = null;
                _background.texture = null;
            }

            _backdrop?.Dispose();
            _backdrop = null;
            _progress = 0.0f;
            _isExpanding = false;
            if (_isBlockingInput && _releaseFrame < 0)
            {
                _releaseFrame = Time.frameCount;
            }
        }

        /// <summary>
        /// 画面が無効化された場合は保留処理と入力停止を残しません。
        /// </summary>
        private void OnDisable()
        {
            ResetPresentation();
            RestoreInput();
            if (_expandIcon != null)
            {
                _expandIcon.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 通常動画とは別階層に生成した拡大表示とアイコンを破棄します。
        /// </summary>
        private void OnDestroy()
        {
            if (_overlay != null)
            {
                Destroy(_overlay.gameObject);
            }

            if (_expandIcon != null)
            {
                Destroy(_expandIcon.gameObject);
            }
        }
    }
}
