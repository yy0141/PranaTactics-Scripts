using UnityEngine;

using PranaTactics.Prana;
using PranaTactics.Pranam;

namespace PranaTactics.Validation
{
    /// <summary>
    /// 専用シーンでパルスと対象の干渉マテリアルを繰り返し比較表示します。
    /// </summary>
    public sealed class StealthBreakVfxPreview : MonoBehaviour
    {
        [SerializeField]
        private StealthBreakTrapperPranamData _trapData;
        [SerializeField]
        private Renderer[] _targets;
        private MaterialPropertyBlock _properties;
        private float _startedAt = -10.0f;

        /// <summary>
        /// Unityのメインスレッドで描画プロパティを準備します。
        /// </summary>
        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
        }

        /// <summary>
        /// 通常のTrapper経路と共通のコントローラーでVFXを再生します。
        /// </summary>
        private void Update()
        {
            if (_trapData == null || _trapData.EffectProfile == null)
            {
                return;
            }
            StealthBreakEffectProfile profile = _trapData.EffectProfile;
            if (Time.time - _startedAt > 6.0f)
            {
                _startedAt = Time.time;
                StealthBreakTrapEffectController.PlayTrapActivateEffect(
                    transform.position, _trapData.EffectRadius, profile, gameObject.scene);
            }
            float elapsed = Time.time - _startedAt;
            float fade = 1.0f - Mathf.Clamp01((elapsed - 4.0f) / profile.FadeDuration);
            _properties.SetColor("_MainColor", profile.MainColor);
            _properties.SetFloat("_Flash", (1.0f - Mathf.Clamp01(elapsed / profile.RevealDuration)) * fade);
            _properties.SetFloat("_Strength", profile.LoopGlowIntensity * fade *
                (0.65f + 0.35f * Mathf.Sin(elapsed * Mathf.PI * 2.0f / profile.PulseInterval)));
            foreach (Renderer target in _targets)
            {
                if (target != null)
                {
                    target.SetPropertyBlock(_properties, 1);
                }
            }
        }
    }
}
