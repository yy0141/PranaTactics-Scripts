using System;

namespace PranaTactics.AI.Operator
{
    public enum OperatorNoticeKind
    {
        [UnityEngine.InspectorName("攻撃警戒")]
        AttackWarning = 1,
        [UnityEngine.InspectorName("攻撃注意")]
        AttackCaution = 6,
        [UnityEngine.InspectorName("奇襲警戒")]
        AmbushWarning = 7,
        [UnityEngine.InspectorName("離脱を推奨")]
        RecommendWithdrawal = 2
    }

    /// <summary>
    /// チーム内で共有するオペレーターの発話内容を保持する通信DTOです。
    /// </summary>
    [Serializable]
    public sealed class OperatorNotice
    {
        public OperatorNoticeKind Kind;
        public int TeamId;
        public int SubjectId;
        public int EnemyId;
        public int X;
        public int Y;
        public int Turn;
        public int Sequence;
        public int SourceId;
    }

    /// <summary>
    /// 現時点で成立している危険と、その原因となる敵を表します。
    /// </summary>
    public sealed class OperatorRisk
    {
        public OperatorNotice Notice { get; }
        public string EvidenceKey { get; }

        /// <summary>
        /// 同じ危険の継続と新しい敵による危険を区別する観測を作成します。
        /// </summary>
        /// <param name="evidenceKey">
        /// 危険の原因となる敵ID群から作成した識別子です。
        /// </param>
        public OperatorRisk(OperatorNotice notice, string evidenceKey)
        {
            Notice = notice ?? throw new ArgumentNullException(nameof(notice));
            EvidenceKey = evidenceKey ?? throw new ArgumentNullException(nameof(evidenceKey));
        }
    }
}
