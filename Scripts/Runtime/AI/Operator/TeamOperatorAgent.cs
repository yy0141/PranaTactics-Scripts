using System;
using System.Collections.Generic;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// チーム専属の発話待ちと危険の継続履歴を管理します。
    /// </summary>
    /// <remarks>
    /// 危険が継続している間は同じ原因の通知を繰り返しません。
    /// 観測の瞬断で連呼しないよう、1秒以上解消してから再発した危険を新規として扱います。
    /// </remarks>
    public sealed class TeamOperatorAgent
    {
        /// <summary>
        /// 同じ危険の発話済み原因と、解消を最初に確認した時刻です。
        /// </summary>
        private sealed class RiskEpisode
        {
            public HashSet<string> SpokenEnemies { get; } = new();
            public double? ClearedAt { get; set; }
        }

        /// <summary>
        /// 確認済みの危険の履歴です。
        /// </summary>
        private readonly Dictionary<(OperatorNoticeKind, int), RiskEpisode> _episodes = new();

        /// <summary>
        /// 現在も成立している危険です。
        /// </summary>
        private readonly Dictionary<(OperatorNoticeKind, int), OperatorRisk> _current = new();

        /// <summary>
        /// チームで共有する単一の発話枠です。
        /// </summary>
        private readonly OperatorSpeechQueue _speech = new();

        /// <summary>
        /// 自チームと、ソロの場合の支援対象です。
        /// </summary>
        private readonly int _teamId;
        private readonly int _focusUnitId;

        /// <summary>
        /// 担当チームと任意の専属支援対象を設定します。
        /// </summary>
        public TeamOperatorAgent(int teamId, int focusUnitId = -1)
        {
            _teamId = teamId;
            _focusUnitId = focusUnitId;
        }

        /// <summary>
        /// 現在の観測へ候補を完全に置き換え、解消済みの危険を破棄します。
        /// </summary>
        public void Evaluate(IReadOnlyList<OperatorRisk> risks, double now)
        {
            if (risks == null)
            {
                throw new ArgumentNullException(nameof(risks));
            }
            _current.Clear();
            _speech.ClearCandidates();
            foreach (OperatorRisk risk in risks)
            {
                if (risk == null || risk.Notice.TeamId != _teamId ||
                    (_focusUnitId >= 0 && risk.Notice.SubjectId != _focusUnitId))
                {
                    continue;
                }
                var key = (risk.Notice.Kind, risk.Notice.SubjectId);
                if (!_episodes.TryGetValue(key, out RiskEpisode episode))
                {
                    episode = new RiskEpisode();
                    _episodes.Add(key, episode);
                }
                else if (episode.ClearedAt.HasValue && now - episode.ClearedAt.Value >= 1.0)
                {
                    episode.SpokenEnemies.Clear();
                }
                episode.ClearedAt = null;
                _current[key] = risk;
                if (HasNewEnemy(risk.EvidenceKey, episode.SpokenEnemies))
                {
                    _speech.Submit(risk);
                }
            }
            foreach (var pair in _episodes)
            {
                if (!_current.ContainsKey(pair.Key) && !pair.Value.ClearedAt.HasValue)
                {
                    pair.Value.ClearedAt = now;
                }
            }
        }

        /// <summary>
        /// 現在有効かつ音声素材を持つ最優先の通知を取得します。
        /// </summary>
        public bool TryTake(double now, Predicate<OperatorNoticeKind> hasVoice, out OperatorNotice notice)
        {
            notice = null;
            if (!_speech.TryTake(now, risk => _current.ContainsKey((risk.Notice.Kind, risk.Notice.SubjectId)) &&
                    HasNewEnemy(risk.EvidenceKey, _episodes[(risk.Notice.Kind, risk.Notice.SubjectId)].SpokenEnemies) &&
                    (hasVoice == null || hasVoice(risk.Notice.Kind)), out OperatorRisk chosen))
            {
                return false;
            }
            notice = chosen.Notice;
            foreach (var pair in _current)
            {
                if (pair.Value.Notice.SubjectId == notice.SubjectId &&
                    OperatorSpeechQueue.GetPriority(pair.Value.Notice.Kind) <= OperatorSpeechQueue.GetPriority(notice.Kind))
                {
                    foreach (string enemy in pair.Value.EvidenceKey.Split(','))
                    {
                        _episodes[pair.Key].SpokenEnemies.Add(enemy);
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// 音声の途中と終了後6秒間は、次の発話を開始させません。
        /// </summary>
        public void Reserve(double now, double duration)
        {
            _speech.Reserve(now, duration);
        }

        /// <summary>
        /// 敵が減っただけでは再通知せず、新しい攻撃元が加わった場合だけ悪化と判断します。
        /// </summary>
        private static bool HasNewEnemy(string evidence, HashSet<string> spokenEnemies)
        {
            foreach (string enemy in evidence.Split(','))
            {
                if (!spokenEnemies.Contains(enemy))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
