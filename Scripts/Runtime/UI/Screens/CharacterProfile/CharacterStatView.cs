using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.CharacterProfile
{
    /// <summary>
    /// キャラクターの能力値とバーを描画します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterStatView : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _value;

        [SerializeField]
        private Image _fill;

        [Min(0.01f)]
        [SerializeField]
        private float _maximum = 100.0f;

        /// <summary>
        /// 不正な値を補正し、数値とバーを更新します。
        /// </summary>
        public void SetValue(float value)
        {
            float safeValue = float.IsNaN(value) || float.IsInfinity(value) ? 0.0f : Mathf.Max(0.0f, value);
            _value.text = safeValue.ToString("0.#", CultureInfo.InvariantCulture);
            float ratio = Mathf.Clamp01(safeValue / Mathf.Max(0.01f, _maximum));
            RectTransform track = (RectTransform)_fill.transform.parent;
            _fill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, track.rect.width * ratio);
        }
    }
}
