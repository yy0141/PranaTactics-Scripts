using System;

using PranaTactics.Match.Solo.Formation;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// カードの押下とドラッグを区別し、有効な交換先への解放だけを確定します。
    /// </summary>
    public sealed class FormationCardDragGesture
    {
        private const float k_ThresholdPixels = 8.0f;
        private float _pressX;
        private float _pressY;

        public int SourceIndex { get; private set; } = -1;
        public bool IsPressed => SourceIndex >= 0;
        public bool IsDragging { get; private set; }

        /// <summary>
        /// 押下した枠と画面上の開始位置を記録します。
        /// </summary>
        public void Begin(int source, float screenX, float screenY)
        {
            if (source < 0 || source >= SoloFormationBook.k_MemberCount)
            {
                throw new ArgumentOutOfRangeException(nameof(source));
            }

            Reset();
            SourceIndex = source;
            _pressX = screenX;
            _pressY = screenY;
        }

        /// <summary>
        /// 解放フレームも含めた移動量でドラッグ開始を判定します。
        /// </summary>
        public void Move(float screenX, float screenY)
        {
            if (!IsPressed)
            {
                return;
            }

            float deltaX = screenX - _pressX;
            float deltaY = screenY - _pressY;
            IsDragging |= deltaX * deltaX + deltaY * deltaY >= k_ThresholdPixels * k_ThresholdPixels;
        }

        /// <summary>
        /// 異なる有効な枠へドラッグした場合だけ交換元を返し、押下状態を解除します。
        /// </summary>
        public bool TryComplete(int target, out int source)
        {
            bool canSwap = IsDragging && target >= 0 && target < SoloFormationBook.k_MemberCount && target != SourceIndex;
            source = canSwap ? SourceIndex : -1;
            Reset();
            return canSwap;
        }

        /// <summary>
        /// キャンセル時の押下状態を破棄します。
        /// </summary>
        public void Reset()
        {
            SourceIndex = -1;
            IsDragging = false;
        }
    }
}
