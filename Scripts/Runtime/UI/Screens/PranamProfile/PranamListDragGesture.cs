namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 一覧の左押下をクリックとドラッグに分け、表示座標でのスクロール量を計算します。
    /// </summary>
    internal sealed class PranamListDragGesture
    {
        /// <summary>
        /// クリックからドラッグへ切り替える画面上の移動量です。
        /// </summary>
        private const float k_ThresholdPixels = 8.0f;

        private float _pressX;
        private float _pressY;
        private float _pressLocalY;
        private float _pressOffset;

        public bool IsPressed { get; private set; }
        public bool IsDragging { get; private set; }
        public float Offset { get; private set; }

        /// <summary>
        /// 押下位置とスクロール開始位置を保存します。
        /// </summary>
        public void Begin(float screenX, float screenY, float localY, float offset)
        {
            _pressX = screenX;
            _pressY = screenY;
            _pressLocalY = localY;
            _pressOffset = offset;
            Offset = offset;
            IsPressed = true;
            IsDragging = false;
        }

        /// <summary>
        /// 解放フレームも含めて最終位置を反映し、一度ドラッグした操作をクリックへ戻しません。
        /// </summary>
        public void Update(float screenX, float screenY, float localY)
        {
            if (!IsPressed)
            {
                return;
            }

            float deltaX = screenX - _pressX;
            float deltaY = screenY - _pressY;
            IsDragging |= deltaX * deltaX + deltaY * deltaY >= k_ThresholdPixels * k_ThresholdPixels;
            if (IsDragging)
            {
                Offset = _pressOffset + localY - _pressLocalY;
            }
        }

        /// <summary>
        /// キャンセル、解放または絞り込みで押下状態を破棄します。
        /// </summary>
        public void Reset()
        {
            IsPressed = false;
            IsDragging = false;
        }
    }
}
