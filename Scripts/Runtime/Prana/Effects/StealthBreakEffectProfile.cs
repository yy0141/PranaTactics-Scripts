using UnityEngine;
using UnityEngine.VFX;

namespace PranaTactics.Prana
{
    /// <summary>
    /// ジャミングパルスと対象の干渉表示の調整値を保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/VFX/Stealth Break Profile")]
    public sealed class StealthBreakEffectProfile : ScriptableObject
    {
        [SerializeField]
        private VisualEffectAsset _pulseGraph;
        [SerializeField]
        private Material _pulseMaterial;
        [SerializeField]
        private Material _revealMaterial;
        [SerializeField, Range(256, 1024)]
        private int _textureResolution = 512;
        [SerializeField, Min(0.01f)]
        private float _chargeDuration = 0.15f;
        [SerializeField, Min(0.01f)]
        private float _expansionDuration = 0.65f;
        [SerializeField, Min(0.01f)]
        private float _fadeDuration = 0.5f;
        [SerializeField, Min(0.01f)]
        private float _ringWidth = 1.1f;
        [SerializeField, Range(0.0f, 1.0f)]
        private float _ringOpacity = 0.95f;
        [SerializeField, ColorUsage(true, true)]
        private Color _mainColor = new Color(0.25f, 3.5f, 4.0f, 1.0f);
        [SerializeField, Range(0.0f, 1.0f)]
        private float _noiseIntensity = 0.25f;
        [SerializeField, Range(0, 8)]
        private int _branchCount = 3;
        [SerializeField, Min(0.01f)]
        private float _branchLength = 1.2f;
        [SerializeField, Min(0.001f)]
        private float _branchWidth = 0.045f;
        [SerializeField, Min(0.01f)]
        private float _branchLifetime = 0.12f;
        [SerializeField, Min(0.01f)]
        private float _revealDuration = 0.35f;
        [SerializeField, Range(0.0f, 1.0f)]
        private float _loopGlowIntensity = 0.4f;
        [SerializeField, Min(0.01f)]
        private float _pulseInterval = 0.8f;
        [SerializeField, Min(0.001f)]
        private float _groundOffset = 0.35f;

        public VisualEffectAsset PulseGraph => _pulseGraph;
        public Material PulseMaterial => _pulseMaterial;
        public Material RevealMaterial => _revealMaterial;
        public int TextureResolution => Mathf.Clamp(_textureResolution, 256, 1024);
        public float ChargeDuration => Mathf.Max(0.01f, _chargeDuration);
        public float ExpansionDuration => Mathf.Max(0.01f, _expansionDuration);
        public float FadeDuration => Mathf.Max(0.01f, _fadeDuration);
        public float RingWidth => Mathf.Max(0.01f, _ringWidth);
        public float RingOpacity => Mathf.Clamp01(_ringOpacity);
        public Color MainColor => _mainColor;
        public float NoiseIntensity => Mathf.Clamp01(_noiseIntensity);
        public int BranchCount => Mathf.Clamp(_branchCount, 0, 8);
        public float BranchLength => Mathf.Max(0.01f, _branchLength);
        public float BranchWidth => Mathf.Max(0.001f, _branchWidth);
        public float BranchLifetime => Mathf.Max(0.01f, _branchLifetime);
        public float RevealDuration => Mathf.Max(0.01f, _revealDuration);
        public float LoopGlowIntensity => Mathf.Clamp01(_loopGlowIntensity);
        public float PulseInterval => Mathf.Max(0.01f, _pulseInterval);
        public float GroundOffset => Mathf.Max(0.001f, _groundOffset);
        public float Lifetime => ChargeDuration + ExpansionDuration + FadeDuration;
    }
}
