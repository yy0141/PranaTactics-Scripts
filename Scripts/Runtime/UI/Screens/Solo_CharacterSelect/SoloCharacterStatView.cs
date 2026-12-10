using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロ選択の能力値を描画します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloCharacterStatView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _value;

        [SerializeField]
        private Image _fill;

        [Min(0.01f)]
        [SerializeField]
        private float _maximum = 100.0f;

        /// <summary>
        /// 不正値を補正して能力値の表示を更新します。
        /// </summary>
        public void SetValue(float value)
        {
            float safeValue = float.IsNaN(value) || float.IsInfinity(value) ? 0.0f : Mathf.Max(0.0f, value);
            _value.text = safeValue.ToString("0.#", CultureInfo.InvariantCulture);
            _fill.fillAmount = Mathf.Clamp01(safeValue / Mathf.Max(0.01f, _maximum));
        }
    }
}
