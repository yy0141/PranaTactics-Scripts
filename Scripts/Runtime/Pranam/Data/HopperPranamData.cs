using UnityEngine;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 装備中に使用できる登坂上限を保持します。
    /// </summary>
    [CreateAssetMenu(fileName = "Hopper", menuName = "Prana Tactics/Pranam/Option/Hopper")]
    public sealed class HopperPranamData : OptionPranamData
    {
        /// <summary>
        /// 通常の上限を超えて登れる最大段数です。
        /// </summary>
        [Min(0)]
        [SerializeField]
        private int _maximumClimbStep = 3;

        public int MaximumClimbStep => Mathf.Max(0, _maximumClimbStep);
        protected override string RuntimeBehaviorName => nameof(Hopper);
    }
}
