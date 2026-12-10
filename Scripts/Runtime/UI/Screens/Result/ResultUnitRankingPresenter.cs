using PranaTactics.Match.Results;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// Unit戦績のページと同順位の表示判断を管理します。
    /// </summary>
    public sealed class ResultUnitRankingPresenter
    {
        private readonly UiPagePresenter<UnitResult> _page;

        public int LocalPlayerId { get; private set; } = -1;
        public string RangeLabel => _page.GetRangeLabel("UNITS");

        /// <summary>
        /// 表示行数を受け取ります。
        /// </summary>
        public ResultUnitRankingPresenter(int pageSize)
        {
            _page = new UiPagePresenter<UnitResult>(pageSize);
        }

        /// <summary>
        /// 閲覧位置を保持して確定済みの戦績を受け取ります。
        /// </summary>
        public void Bind(MatchResultSnapshot result)
        {
            LocalPlayerId = result?.LocalPlayerId ?? -1;
            _page.Bind(result?.Units);
        }

        /// <summary>
        /// 閲覧中の一覧を送ります。
        /// </summary>
        public void StepRows(int direction)
        {
            _page.Step(direction);
        }

        /// <summary>
        /// 同率順位を含む表示対象を取得します。
        /// </summary>
        public bool TryGetRow(int row, out UnitResult unit, out int rank)
        {
            if (!_page.TryGetRow(row, out unit, out int position))
            {
                rank = 0;
                return false;
            }

            rank = position + 1;
            while (rank > 1 && unit.HasSameRankingScore(_page.Items[rank - 2]))
            {
                rank--;
            }

            return true;
        }

        /// <summary>
        /// 引き継いだUnitは全体値とプレイヤー操作の内訳を併記します。
        /// </summary>
        public static string FormatStat(float total, float player, bool showBreakdown)
        {
            return showBreakdown ? $"{total:0}（{player:0}）" : total.ToString("0");
        }
    }
}
