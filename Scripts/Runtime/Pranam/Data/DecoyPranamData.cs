using UnityEngine;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// マップ専用デコイの生成上限、寿命とランダム行動の時間を保持します。
    /// </summary>
    [CreateAssetMenu(fileName = "Decoy", menuName = "Prana Tactics/Pranam/Option/Decoy")]
    public sealed class DecoyPranamData : OptionPranamData
    {
        /// <summary>
        /// 同一UnitがMain/Subを合算して1ターンに生成できる数です。
        /// </summary>
        [Min(1)]
        [SerializeField]
        private int _maximumPerTurn = 5;

        /// <summary>
        /// 生成ターンの終了も含め、何回目のミクロ終了で消滅するかを指定します。
        /// </summary>
        [Min(1)]
        [SerializeField]
        private int _lifetimeMicroPhases = 2;

        /// <summary>
        /// ランダム停止時間の下限と上限です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _minimumStopSeconds = 0.5f;
        [Min(0.1f)]
        [SerializeField]
        private float _maximumStopSeconds = 2.0f;

        public int MaximumPerTurn => Mathf.Max(1, _maximumPerTurn);
        public int LifetimeMicroPhases => Mathf.Max(1, _lifetimeMicroPhases);
        public float MinimumStopSeconds => Mathf.Max(0.1f, _minimumStopSeconds);
        public float MaximumStopSeconds => Mathf.Max(MinimumStopSeconds, _maximumStopSeconds);
        protected override string RuntimeBehaviorName => nameof(Decoy);
    }
}
