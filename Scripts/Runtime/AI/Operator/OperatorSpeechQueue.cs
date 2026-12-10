using System;
using System.Collections.Generic;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// 現在有効な危険だけを優先度順に取り出し、音声終了後の6秒間隔を保ちます。
    /// </summary>
    public sealed class OperatorSpeechQueue
    {
        /// <summary>
        /// 再評価で更新された発話候補です。
        /// </summary>
        private readonly Dictionary<(OperatorNoticeKind, int), OperatorRisk> _pending = new();

        /// <summary>
        /// 再生中の音声と発話間隔が終了する時刻です。
        /// </summary>
        private double _availableAt;

        public static double MinimumSpeechGapSeconds => 6.0;

        /// <summary>
        /// 同じ種類・対象の候補を最新の観測へ置き換えます。
        /// </summary>
        public void Submit(OperatorRisk risk)
        {
            if (risk != null && Enum.IsDefined(typeof(OperatorNoticeKind), risk.Notice.Kind))
            {
                _pending[(risk.Notice.Kind, risk.Notice.SubjectId)] = risk;
            }
        }

        /// <summary>
        /// 直前の観測でも成立し、音声が用意されている最優先の危険を取得します。
        /// </summary>
        public bool TryTake(double now, Predicate<OperatorRisk> isRelevant, out OperatorRisk risk)
        {
            risk = null;
            if (!IsFinite(now) || now < _availableAt)
            {
                return false;
            }
            foreach (OperatorRisk candidate in _pending.Values)
            {
                if (isRelevant != null && !isRelevant(candidate))
                {
                    continue;
                }
                if (risk == null || GetPriority(candidate.Notice.Kind) > GetPriority(risk.Notice.Kind) ||
                    (candidate.Notice.Kind == risk.Notice.Kind && candidate.Notice.SubjectId < risk.Notice.SubjectId))
                {
                    risk = candidate;
                }
            }
            if (risk == null)
            {
                return false;
            }
            _pending.Remove((risk.Notice.Kind, risk.Notice.SubjectId));
            return true;
        }

        /// <summary>
        /// 実際の音声長と、終了後の最低6秒を予約します。
        /// </summary>
        public void Reserve(double now, double duration)
        {
            if (!IsFinite(now) || !IsFinite(duration) || duration < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(duration));
            }
            _availableAt = now + duration + MinimumSpeechGapSeconds;
        }

        /// <summary>
        /// 発話間隔を保持して、前回の観測候補だけを消去します。
        /// </summary>
        public void ClearCandidates()
        {
            _pending.Clear();
        }

        /// <summary>
        /// フェイズ終了時に発話待ちと予約時刻を解除します。
        /// </summary>
        public void Clear()
        {
            ClearCandidates();
            _availableAt = 0.0;
        }

        /// <summary>
        /// 合意した4種類の優先順位を取得します。
        /// </summary>
        internal static int GetPriority(OperatorNoticeKind kind)
        {
            return kind switch
            {
                OperatorNoticeKind.RecommendWithdrawal => 4,
                OperatorNoticeKind.AttackWarning => 3,
                OperatorNoticeKind.AmbushWarning => 2,
                OperatorNoticeKind.AttackCaution => 1,
                _ => 0
            };
        }

        /// <summary>
        /// 時刻または音声長が有限値か確認します。
        /// </summary>
        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
