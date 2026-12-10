using UnityEngine;

using PranaTactics.Settings;
using PranaTactics.UI.Interaction;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 兵装一覧の左ドラッグ、縦スライダーとホイールを処理します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamListScroll : RepeatClickBehaviorBase, IClickableCondition
    {
        [SerializeField]
        private PranamProfileView _view;

        [SerializeField]
        private RectTransform _viewport;

        [SerializeField]
        private RectTransform _content;

        [SerializeField]
        private RectTransform _handle;

        [Min(1.0f)]
        [SerializeField]
        private float _wheelSpeed = 96.0f;

        private float _offset;

        private float _grabOffset;

        private bool _isDragging;

        /// <summary>
        /// アイコンと一覧余白から開始する左ドラッグの状態です。
        /// </summary>
        private readonly PranamListDragGesture _contentGesture = new();

        /// <summary>
        /// ドラッグにならなかった場合に選択する押下元の行です。
        /// </summary>
        private int _pressedRow = -1;

        private RectTransform _pressedRowRect;

        private RectTransform Track => (RectTransform)transform;

        private float MaximumOffset => Mathf.Max(0.0f, _content.rect.height - _viewport.rect.height);

        private Camera EventCamera
        {
            get
            {
                Canvas canvas = GetComponentInParent<Canvas>().rootCanvas;
                return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            }
        }

        /// <summary>
        /// 超過分があり、画面が操作可能な場合だけドラッグを許可します。
        /// </summary>
        public bool CanClick()
        {
            return _view != null && _view.CanInteract && MaximumOffset > 0.01f;
        }

        /// <summary>
        /// 一覧内にポインターがある場合だけホイール移動を反映します。
        /// </summary>
        private void Update()
        {
            if (_view == null || !_view.CanInteract || !Application.isFocused)
            {
                _isDragging = false;
                CancelContentPress();
                return;
            }

            UpdateContentDrag();
            float wheel = SettingsManager.Current.Controls.ApplyScrollDirection(Input.mouseScrollDelta.y);

            if (!_isDragging && !_contentGesture.IsPressed && CanClick() && Mathf.Abs(wheel) > 0.001f &&
                (RectTransformUtility.RectangleContainsScreenPoint(_viewport, Input.mousePosition, EventCamera) ||
                 RectTransformUtility.RectangleContainsScreenPoint(Track, Input.mousePosition, EventCamera)))
            {
                SetOffset(_offset - wheel * _wheelSpeed);
            }
        }

        /// <summary>
        /// アイコンの選択を解放まで保留し、同じ押下を一覧ドラッグにも使用します。
        /// </summary>
        public void BeginRowPress(int row, RectTransform rowRect)
        {
            if (_view == null || !_view.CanInteract || !Application.isFocused || !Input.GetMouseButtonDown(0))
            {
                return;
            }

            if (!_contentGesture.IsPressed && !BeginContentPress())
            {
                return;
            }

            _pressedRow = row;
            _pressedRowRect = rowRect;
        }

        /// <summary>
        /// 一覧内の押下位置を保存します。行のない余白からも開始できます。
        /// </summary>
        private bool BeginContentPress()
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, Input.mousePosition, EventCamera) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _viewport, Input.mousePosition, EventCamera, out Vector2 local))
            {
                return false;
            }

            _contentGesture.Begin(Input.mousePosition.x, Input.mousePosition.y, local.y, _offset);
            _pressedRow = -1;
            _pressedRowRect = null;
            return true;
        }

        /// <summary>
        /// 一覧外まで続くドラッグを反映し、動かさず同じ行で解放した場合だけ選択します。
        /// </summary>
        private void UpdateContentDrag()
        {
            if (Input.GetMouseButtonDown(0) && !_contentGesture.IsPressed && !_isDragging)
            {
                BeginContentPress();
            }

            if (!_contentGesture.IsPressed)
            {
                return;
            }

            bool released = Input.GetMouseButtonUp(0);
            if ((!Input.GetMouseButton(0) && !released) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _viewport, Input.mousePosition, EventCamera, out Vector2 local))
            {
                CancelContentPress();
                return;
            }

            _contentGesture.Update(Input.mousePosition.x, Input.mousePosition.y, local.y);
            if (_contentGesture.IsDragging)
            {
                SetOffset(_contentGesture.Offset);
            }

            if (released)
            {
                int row = _pressedRow;
                bool select = !_contentGesture.IsDragging && row >= 0 && _pressedRowRect != null &&
                    RectTransformUtility.RectangleContainsScreenPoint(_viewport, Input.mousePosition, EventCamera) &&
                    RectTransformUtility.RectangleContainsScreenPoint(_pressedRowRect, Input.mousePosition, EventCamera);
                CancelContentPress();
                if (select)
                {
                    _view.SelectRow(row);
                }
            }
        }

        /// <summary>
        /// 中断した押下から兵装が選択されないよう、行とドラッグ状態を破棄します。
        /// </summary>
        private void CancelContentPress()
        {
            _contentGesture.Reset();
            _pressedRow = -1;
            _pressedRowRect = null;
        }

        /// <summary>
        /// 画面を閉じた場合は保留中のクリックとドラッグを取り消します。
        /// </summary>
        protected override void OnDisable()
        {
            base.OnDisable();
            _isDragging = false;
            CancelContentPress();
        }

        /// <summary>
        /// つまみ内の掴んだ位置を保持し、トラックのクリックではその場所へ移動します。
        /// </summary>
        protected override void OnClickEnter()
        {
            if (!CanClick() || !TryGetPointerPosition(out float position))
            {
                return;
            }

            float top = -_handle.anchoredPosition.y;
            float height = _handle.rect.height;
            _grabOffset = position >= top && position <= top + height ? position - top : height * 0.5f;
            _isDragging = true;
            MoveHandle(position);
        }

        /// <summary>
        /// クリック保持中は、トラック外へ移動してもドラッグを継続します。
        /// </summary>
        protected override void OnClickUpdate()
        {
            if (!Input.GetMouseButton(0))
            {
                _isDragging = false;
            }

            if (_isDragging && TryGetPointerPosition(out float position))
            {
                MoveHandle(position);
            }
        }

        /// <summary>
        /// 別のUI操作や無効化でクリック状態が終了した場合、ドラッグを停止します。
        /// </summary>
        protected override void OnClickExit()
        {
            _isDragging = false;
        }

        /// <summary>
        /// 兵装数に応じてスクロール領域を設定し、位置を先頭へ戻します。
        /// </summary>
        public void SetContentHeight(float height)
        {
            _isDragging = false;
            CancelContentPress();
            _content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(height, _viewport.rect.height));
            SetOffset(0.0f);
        }

        /// <summary>
        /// 装備アイコンから開いた場合など、選択された行が表示枠へ収まるよう移動します。
        /// </summary>
        public void EnsureVisible(RectTransform row)
        {
            float top = -row.anchoredPosition.y;
            float bottom = top + row.rect.height;

            if (top < _offset)
            {
                SetOffset(top);
            }
            else if (bottom > _offset + _viewport.rect.height)
            {
                SetOffset(bottom - _viewport.rect.height);
            }
        }

        /// <summary>
        /// マウス座標をトラック上端からの距離へ変換します。
        /// </summary>
        private bool TryGetPointerPosition(out float position)
        {
            bool success = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                Track, Input.mousePosition, EventCamera, out Vector2 local);
            position = Track.rect.yMax - local.y;
            return success;
        }

        /// <summary>
        /// つまみ位置をコンテンツの移動量へ変換します。
        /// </summary>
        private void MoveHandle(float position)
        {
            float travel = Mathf.Max(0.01f, Track.rect.height - _handle.rect.height);
            SetOffset(Mathf.Clamp01((position - _grabOffset) / travel) * MaximumOffset);
        }

        /// <summary>
        /// 移動量を上下端へ制限し、つまみの大きさと位置を更新します。
        /// </summary>
        private void SetOffset(float offset)
        {
            float maximum = MaximumOffset;
            _offset = Mathf.Clamp(offset, 0.0f, maximum);
            _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, _offset);
            float ratio = Mathf.Clamp01(_viewport.rect.height / Mathf.Max(1.0f, _content.rect.height));
            float height = Mathf.Min(Track.rect.height, Mathf.Max(32.0f, Track.rect.height * ratio));
            _handle.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            float normalized = maximum > 0.0f ? _offset / maximum : 0.0f;
            _handle.anchoredPosition = new Vector2(_handle.anchoredPosition.x, -normalized * (Track.rect.height - height));
        }
    }
}
