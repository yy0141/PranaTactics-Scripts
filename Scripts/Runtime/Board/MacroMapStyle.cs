using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// マクロ都市地図の配色と線・高さ文字の見た目を一括管理します。
    /// </summary>
    [CreateAssetMenu(fileName = "MacroMapStyle", menuName = "Prana Tactics/Board/Macro Map Style")]
    public sealed class MacroMapStyle : ScriptableObject
    {
        /// <summary>
        /// 地面の色です。
        /// </summary>
        [SerializeField]
        private Color _groundColor;

        /// <summary>
        /// 盤面の外枠の色です。
        /// </summary>
        [SerializeField]
        private Color _frameColor;

        /// <summary>
        /// 高さによらず共通の屋根色です。アルファで地面の透け方を指定します。
        /// </summary>
        [SerializeField]
        private Color _roofColor;

        /// <summary>
        /// 建物外周線の色です。
        /// </summary>
        [SerializeField]
        private Color _outlineColor;

        /// <summary>
        /// 地面のヘックス線の色です。
        /// </summary>
        [SerializeField]
        private Color _gridColor;

        /// <summary>
        /// 屋根設備の色です。
        /// </summary>
        [SerializeField]
        private Color _detailColor;

        /// <summary>
        /// 高さ文字の色です。
        /// </summary>
        [SerializeField]
        private Color _heightColor;

        /// <summary>
        /// 高さ文字の縁取り色です。
        /// </summary>
        [SerializeField]
        private Color _heightHaloColor;

        /// <summary>
        /// 正規化したヘックス線の太さです。
        /// </summary>
        [SerializeField, Range(0.001f, 0.1f)]
        private float _gridWidth = 0.025f;

        /// <summary>
        /// ワールド座標での輪郭線の太さです。
        /// </summary>
        [SerializeField, Min(0.01f)]
        private float _outlineWidth = 0.35f;

        /// <summary>
        /// ミニマップで建物の輪郭が消えないように保つ最小ピクセル幅です。
        /// </summary>
        [SerializeField, Min(0.0f)]
        private float _minimapOutlinePixelWidth = 2.0f;

        /// <summary>
        /// ミニマップの屋根設備の線を控えめに保つ最小ピクセル幅です。
        /// </summary>
        [SerializeField, Min(0.0f)]
        private float _minimapDetailPixelWidth = 0.65f;

        /// <summary>
        /// 描画領域の縦1080pxを基準とする、ズームアウト時の高さ数字のピクセル高です。
        /// </summary>
        [Tooltip("縦1080pxの描画領域での文字の高さです。1440pxでは4/3倍、2160pxでは2倍になります。")]
        [SerializeField, Min(1.0f)]
        private float _heightPixelSize = 22.0f;

        /// <summary>
        /// 描画領域の縦1080pxを基準とする、ズームイン時の高さ数字の最大ピクセル高です。
        /// </summary>
        [Tooltip("縦1080pxを基準とする、マクロ最接近時の文字の高さです。描画解像度に比例して拡縮します。")]
        [SerializeField, Min(1.0f)]
        private float _heightZoomedPixelSize = 28.0f;

        /// <summary>
        /// 文字の拡大が完了するマクロのズーム値です。0は最接近、1は全景です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _heightZoomNear;

        /// <summary>
        /// 文字の拡大を開始するマクロのズーム値です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _heightZoomFar = 1.0f;

        /// <summary>
        /// 戦術マップのメイン攻撃範囲の不透明度です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _mainAttackRangeOpacity = 0.5f;

        /// <summary>
        /// 戦術マップのサブ攻撃範囲の不透明度です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _subAttackRangeOpacity = 0.5f;

        /// <summary>
        /// 高さ文字の縁取り幅です。
        /// </summary>
        [SerializeField, Range(0.0f, 0.4f)]
        private float _heightHaloWidth = 0.15f;

        public Color GroundColor => _groundColor;
        public Color FrameColor => _frameColor;
        public Color RoofColor => _roofColor;
        public Color OutlineColor => _outlineColor;
        public Color GridColor => _gridColor;
        public Color DetailColor => _detailColor;
        public Color HeightColor => _heightColor;
        public Color HeightHaloColor => _heightHaloColor;
        public float GridWidth => _gridWidth;
        public float OutlineWidth => _outlineWidth;
        public float MinimapOutlinePixelWidth => Mathf.Max(0.0f, _minimapOutlinePixelWidth);
        public float MinimapDetailPixelWidth => Mathf.Max(0.0f, _minimapDetailPixelWidth);
        public float HeightPixelSize => _heightPixelSize;
        public float HeightHaloWidth => _heightHaloWidth;
        public float MainAttackRangeOpacity => Mathf.Clamp01(_mainAttackRangeOpacity);
        public float SubAttackRangeOpacity => Mathf.Clamp01(_subAttackRangeOpacity);

        /// <summary>
        /// マクロのズーム値から文字の画面サイズを滑らかに補間します。
        /// </summary>
        /// <param name="zoomOut">
        /// 最接近を0、全景を1とするズーム値です。
        /// </param>
        public float GetHeightPixelSize(float zoomOut)
        {
            float near = Mathf.Clamp01(_heightZoomNear);
            float far = Mathf.Max(near + 0.001f, Mathf.Clamp01(_heightZoomFar));
            float blend = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(far, near, zoomOut));
            return Mathf.Lerp(Mathf.Max(1.0f, _heightPixelSize),
                Mathf.Max(_heightPixelSize, _heightZoomedPixelSize), blend);
        }
    }
}
