using UnityEngine;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// 編成カードを下端・右端にそろえ、選択に応じた拡縮と横移動を表示します。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SoloFormationPortraitLayout : MonoBehaviour
    {
        [SerializeField]
        private RectTransform[] _cards;
        [Min(0.01f)]
        [SerializeField]
        private float _selectedScale = 1.0f;
        [Min(0.01f)]
        [SerializeField]
        private float _unselectedScale = 0.85f;
        [Min(0.0f)]
        [SerializeField]
        private float _spacing = 8.0f;
        [Min(0.0f)]
        [SerializeField]
        private float _animationDuration = 0.22f;
        [Range(0, 3)]
        [SerializeField]
        private int _previewSelectedIndex;

        private RectTransform _container;
        private float[] _startScales;
        private int _selectedIndex;
        private float _elapsed;
        private bool _initialized;
        private bool _refreshPending;

        public bool IsAnimating { get; private set; }

        /// <summary>
        /// シーン表示時は完成位置へ配置し、入場時の不要な移動を防ぎます。
        /// </summary>
        private void OnEnable()
        {
            _initialized = false;
            Select(Application.isPlaying ? _selectedIndex : _previewSelectedIndex, false);
        }

        /// <summary>
        /// Inspectorの変更を次の描画更新へ予約します。
        /// </summary>
        private void OnValidate()
        {
            _refreshPending = true;
        }

        /// <summary>
        /// 非選択カードの拡縮と選択カードの拡大を同じ進捗で反映します。
        /// </summary>
        private void Update()
        {
            if (_refreshPending)
            {
                _refreshPending = false;
                _initialized = false;
                Select(Application.isPlaying ? _selectedIndex : _previewSelectedIndex, false);
            }

            if (!_initialized)
            {
                return;
            }

            if (IsAnimating)
            {
                _elapsed += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(_elapsed / Mathf.Max(0.001f, _animationDuration));
                float eased = 1.0f - Mathf.Pow(1.0f - progress, 3.0f);
                ApplyScales(eased);
                IsAnimating = progress < 1.0f;
            }

            ArrangeCards();
        }

        /// <summary>
        /// 現在の表示サイズから選択先へ遷移し、連続クリック時も位置を飛ばしません。
        /// </summary>
        /// <param name="animate">
        /// 実行中に滑らかに遷移させる場合は<c>true</c>です。
        /// </param>
        public void Select(int index, bool animate = true)
        {
            if (_cards == null || _cards.Length != 4 || index < 0 || index >= _cards.Length)
            {
                return;
            }

            foreach (RectTransform card in _cards)
            {
                if (card == null)
                {
                    return;
                }
            }

            if (_initialized && _selectedIndex == index)
            {
                if (!animate)
                {
                    ApplyScales(1.0f);
                    IsAnimating = false;
                    ArrangeCards();
                }

                return;
            }

            _container = (RectTransform)transform;
            _startScales ??= new float[_cards.Length];
            for (int cardIndex = 0; cardIndex < _cards.Length; cardIndex++)
            {
                _startScales[cardIndex] = _cards[cardIndex].localScale.x;
            }

            _selectedIndex = index;
            _elapsed = 0.0f;
            IsAnimating = _initialized && Application.isPlaying && animate && _animationDuration > 0.0f;
            _initialized = true;
            if (!IsAnimating)
            {
                ApplyScales(1.0f);
            }

            ArrangeCards();
        }

        /// <summary>
        /// 文字・操作領域も含めたカード全体の表示倍率を補間します。
        /// </summary>
        private void ApplyScales(float progress)
        {
            for (int index = 0; index < _cards.Length; index++)
            {
                float target = index == _selectedIndex ? _selectedScale : _unselectedScale;
                float scale = Mathf.Lerp(_startScales[index], target, progress);
                _cards[index].localScale = new Vector3(scale, scale, 1.0f);
            }
        }

        /// <summary>
        /// 表示中の実寸から位置を計算し、遷移中も間隔と全体の右端・下端を維持します。
        /// </summary>
        private void ArrangeCards()
        {
            Rect bounds = _container.rect;
            float width = _spacing * (_cards.Length - 1);
            foreach (RectTransform card in _cards)
            {
                width += card.rect.width * card.localScale.x;
            }

            float left = bounds.xMax - width;
            foreach (RectTransform card in _cards)
            {
                float cardWidth = card.rect.width * card.localScale.x;
                float cardHeight = card.rect.height * card.localScale.y;
                card.anchoredPosition = new Vector2(
                    left - bounds.xMin + cardWidth * card.pivot.x,
                    cardHeight * card.pivot.y - bounds.height);
                left += cardWidth + _spacing;
            }
        }
    }
}
