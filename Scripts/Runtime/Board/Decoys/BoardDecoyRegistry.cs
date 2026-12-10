using System;
using System.Collections.Generic;

namespace PranaTactics.Board
{
    /// <summary>
    /// Unit別・ターン別の生成数と、チームごとに見破ったデコイを管理します。
    /// </summary>
    internal sealed class BoardDecoyRegistry
    {
        /// <summary>
        /// 削除後も同じ生成要求を再適用しないための識別子と使用数です。
        /// </summary>
        private readonly HashSet<string> _created = new();
        private readonly Dictionary<(int Owner, int Turn), int> _counts = new();
        private readonly Dictionary<string, HashSet<int>> _discovered = new();

        /// <summary>
        /// 生成ターンも1回と数え、指定回数目のミクロ終了ターンを求めます。
        /// </summary>
        public static int CalculateExpiryTurn(int createdTurn, int microPhases)
        {
            return (int)Math.Min(int.MaxValue, (long)createdTurn + Math.Max(1, microPhases) - 1);
        }

        /// <summary>
        /// 同一Unitの装備側やスロットに依存せず生成上限を検証します。
        /// </summary>
        public bool CanDeploy(int owner, int turn, int maximum)
        {
            return owner >= 0 && maximum > 0 &&
                (!_counts.TryGetValue((owner, turn), out int count) || count < maximum);
        }

        /// <summary>
        /// 重複しない生成を数え、削除や見破りによる生成数の払い戻しを防ぎます。
        /// </summary>
        public bool RecordCreation(string id, int owner, int turn)
        {
            if (string.IsNullOrWhiteSpace(id) || owner < 0 || !_created.Add(id))
            {
                return false;
            }
            _counts.TryGetValue((owner, turn), out int count);
            _counts[(owner, turn)] = count + 1;
            return true;
        }

        /// <summary>
        /// 見破ったチームにだけ、期限まで表示しない状態を設定します。
        /// </summary>
        public bool Discover(string id, int team)
        {
            if (team < 0 || !_created.Contains(id))
            {
                return false;
            }
            if (!_discovered.TryGetValue(id, out HashSet<int> teams))
            {
                teams = new HashSet<int>();
                _discovered.Add(id, teams);
            }
            return teams.Add(team);
        }

        /// <summary>
        /// 観測チームにデコイのマップ表示を許可するか確認します。
        /// </summary>
        public bool IsVisible(string id, int observerTeam)
        {
            return observerTeam >= 0 && _created.Contains(id) &&
                (!_discovered.TryGetValue(id, out HashSet<int> teams) || !teams.Contains(observerTeam));
        }

        /// <summary>
        /// 試合やボードを作り直す際に全情報を破棄します。
        /// </summary>
        public void Clear()
        {
            _created.Clear();
            _counts.Clear();
            _discovered.Clear();
        }
    }
}
