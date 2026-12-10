using System.Globalization;
using TMPro;
using UnityEngine;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 兵装性能の数値とバーを描画します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamMetricView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _label;

        [SerializeField]
        private TMP_Text _value;

        [SerializeField]
        private RectTransform _fill;

        [SerializeField]
        private string _suffix = string.Empty;

        [Min(0.01f)]
        [SerializeField]
        private float _maximum = 100.0f;

        /// <summary>
        /// 攻撃型と防御型に合わせて項目名を切り替えます。
        /// </summary>
        public void SetLabel(string label)
        {
            _label.text = label;
        }

        /// <summary>
        /// 未設定の値をゼロと区別し、不正な数値がバーへ渡らないよう補正します。
        /// </summary>
        public void Show(float? value)
        {
            bool valid = value.HasValue && !float.IsNaN(value.Value) && !float.IsInfinity(value.Value);
            float number = valid ? Mathf.Max(0.0f, value.Value) : 0.0f;
            _value.text = valid ? number.ToString("0.#", CultureInfo.InvariantCulture) + _suffix : "—";
            float maximum = float.IsNaN(_maximum) || float.IsInfinity(_maximum) ? 1.0f : Mathf.Max(0.01f, _maximum);
            RectTransform track = (RectTransform)_fill.parent;
            _fill.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, track.rect.width * Mathf.Clamp01(number / maximum));
        }
    }
}
