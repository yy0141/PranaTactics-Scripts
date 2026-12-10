using System;
using System.Collections.Generic;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// 観測済みの事実から、合意した4種類の戦闘補助候補を作成します。
    /// </summary>
    public static class OperatorRiskRules
    {
        /// <summary>
        /// 攻撃の有効性、本人の視認、敵の攻撃準備と潜伏推定を通知へ変換します。
        /// </summary>
        /// <param name="impactingAttackers">
        /// 現在も命中可能な攻撃を持つ敵IDです。同じ敵の連射や分裂は重複して構いません。
        /// </param>
        /// <param name="visibleEnemies">
        /// 支援対象本人が現在視認している敵IDです。
        /// </param>
        public static List<OperatorRisk> Build(int teamId, int subjectId,
            IEnumerable<int> impactingAttackers, ISet<int> visibleEnemies,
            IEnumerable<int> readyAttackers, IEnumerable<int> possibleAmbushers)
        {
            if (visibleEnemies == null)
            {
                throw new ArgumentNullException(nameof(visibleEnemies));
            }
            var risks = new List<OperatorRisk>();
            var attackers = ToUniqueIds(impactingAttackers);
            if (attackers.Count >= 2)
            {
                Add(risks, OperatorNoticeKind.RecommendWithdrawal, teamId, subjectId, attackers);
            }
            attackers.RemoveWhere(visibleEnemies.Contains);
            Add(risks, OperatorNoticeKind.AttackWarning, teamId, subjectId, attackers);
            Add(risks, OperatorNoticeKind.AttackCaution, teamId, subjectId, ToUniqueIds(readyAttackers));
            Add(risks, OperatorNoticeKind.AmbushWarning, teamId, subjectId, ToUniqueIds(possibleAmbushers));
            return risks;
        }

        /// <summary>
        /// 有効な敵IDだけを、連射数に左右されない集合へまとめます。
        /// </summary>
        private static HashSet<int> ToUniqueIds(IEnumerable<int> ids)
        {
            var unique = new HashSet<int>();
            if (ids != null)
            {
                foreach (int id in ids)
                {
                    if (id >= 0)
                    {
                        unique.Add(id);
                    }
                }
            }
            return unique;
        }

        /// <summary>
        /// 原因が存在する通知だけを、敵IDの順序によらない識別子で追加します。
        /// </summary>
        private static void Add(List<OperatorRisk> risks, OperatorNoticeKind kind,
            int teamId, int subjectId, HashSet<int> enemies)
        {
            if (enemies.Count == 0)
            {
                return;
            }
            var ordered = new List<int>(enemies);
            ordered.Sort();
            risks.Add(new OperatorRisk(new OperatorNotice
            {
                Kind = kind,
                TeamId = teamId,
                SubjectId = subjectId,
                EnemyId = ordered[0]
            }, string.Join(",", ordered)));
        }
    }
}
