using UnityEngine;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// ヴェロスの移動速度と効果時間を保持します。
    /// </summary>
    [CreateAssetMenu(fileName = "Accelerate", menuName = "Prana Tactics/Pranam/Option/Accelerate")]
    public sealed class AcceleratePranamData : OptionPranamData
    {
        /// <summary>
        /// 接地中の移動に適用し、ジャンプの加速倍率の計算にも使う速度です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _groundMoveSpeed = 40.0f;

        /// <summary>
        /// 通常の滞空時間に対するジャンプ加速の上限です。1で通常と同じ時間になります。
        /// </summary>
        [Min(1.0f)]
        [SerializeField]
        private float _maximumJumpSpeedMultiplier = 2.0f;

        /// <summary>
        /// 発動時から数える効果時間です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _duration = 2.0f;

        public float GroundMoveSpeed => _groundMoveSpeed;
        public float MaximumJumpSpeedMultiplier => _maximumJumpSpeedMultiplier;
        public float Duration => _duration;
        protected override string RuntimeBehaviorName => nameof(Accelerate);
    }
}
