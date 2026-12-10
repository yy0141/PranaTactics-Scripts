using UnityEngine;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 強化レーダーの水平索敵半径と有効時間を保持します。
    /// </summary>
    [CreateAssetMenu(fileName = "EnhancedRadar", menuName = "Prana Tactics/Pranam/Option/Enhanced Radar")]
    public sealed class EnhancedRadarPranamData : OptionPranamData
    {
        /// <summary>
        /// 遮蔽物と高低差を無視する索敵半径です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _radius = 150.0f;

        /// <summary>
        /// 発動から索敵を継続する秒数です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _duration = 5.0f;

        public float Radius => _radius;
        public float Duration => _duration;
        protected override string RuntimeBehaviorName => nameof(EnhancedRadar);
    }
}
