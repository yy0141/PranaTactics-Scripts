using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 重力拘束の材質、高さと演出時間を保持します。効果半径と拘束時間は兵装データが保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/VFX/Gravity Restraint Profile")]
    public sealed class GravityRestraintEffectProfile : ScriptableObject
    {
        [SerializeField]
        private GravityRestraintVfxController _targetPrefab;
        [SerializeField]
        private GravityRestraintVfxController _activationPrefab;
        [SerializeField, Min(0.1f)]
        private float _fieldHeight = 1.8f;
        [SerializeField, Min(0.01f)]
        private float _activationDuration = 0.45f;
        [SerializeField, Min(0.01f)]
        private float _releaseDuration = 0.3f;
        [SerializeField, Min(0.01f)]
        private float _ringWidth = 0.08f;
        [SerializeField, Min(1.0f)]
        private float _ringExpansionScale = 1.5f;
        [SerializeField, Range(0.0f, 0.4f)]
        private float _fieldOpacity = 0.2f;
        [SerializeField, ColorUsage(true, true)]
        private Color _mainColor = new Color(0.47f, 0.4f, 0.86f, 1.0f);
        [SerializeField, ColorUsage(true, true)]
        private Color _glowColor = new Color(0.78f, 0.73f, 1.0f, 1.0f);
        [SerializeField, Min(0.01f)]
        private float _groundOffset = 0.35f;

        public GravityRestraintVfxController TargetPrefab => _targetPrefab;
        public GravityRestraintVfxController ActivationPrefab => _activationPrefab;
        public float FieldHeight => Mathf.Max(0.1f, _fieldHeight);
        public float ActivationDuration => Mathf.Max(0.01f, _activationDuration);
        public float ReleaseDuration => Mathf.Max(0.01f, _releaseDuration);
        public float RingWidth => Mathf.Max(0.01f, _ringWidth);
        public float RingExpansionScale => Mathf.Max(1.0f, _ringExpansionScale);
        public float FieldOpacity => Mathf.Clamp(_fieldOpacity, 0.0f, 0.4f);
        public Color MainColor => _mainColor;
        public Color GlowColor => _glowColor;
        public float GroundOffset => Mathf.Max(0.01f, _groundOffset);
    }
}
