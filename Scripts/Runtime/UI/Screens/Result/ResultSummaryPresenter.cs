using System.Linq;

using PranaTactics.Match.Results;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// チーム戦績の表示対象とページ状態を管理します。
    /// </summary>
    public sealed class ResultSummaryPresenter
    {
        private readonly UiPagePresenter<TeamResult> _page;
        private MatchResultSnapshot _result;

        public TeamResult LocalTeam { get; private set; }
        public int LocalTeamId => _result?.LocalTeamId ?? -1;
        public string OutcomeText => _result?.Outcome.ToString().ToUpperInvariant() ?? "RESULT";
        public int OutcomeStyle => _result == null || _result.Outcome == MatchOutcome.Victory
            ? 0 : _result.Outcome == MatchOutcome.Defeat ? 1 : 2;
        public string RangeLabel => _page.GetRangeLabel("TEAMS");

        /// <summary>
        /// 表示行数を受け取ります。
        /// </summary>
        public ResultSummaryPresenter(int pageSize)
        {
            _page = new UiPagePresenter<TeamResult>(pageSize);
        }

        /// <summary>
        /// 自チームの集計と全チームの一覧を更新します。
        /// </summary>
        public void Bind(MatchResultSnapshot result)
        {
            _result = result;
            LocalTeam = result?.Teams.FirstOrDefault(team => team.TeamId == result.LocalTeamId);
            _page.Bind(result?.Teams);
        }

        /// <summary>
        /// 閲覧中の一覧を送ります。
        /// </summary>
        public void StepRows(int direction)
        {
            _page.Step(direction);
        }

        /// <summary>
        /// 行へ描画する集計値を取得します。
        /// </summary>
        public bool TryGetRow(int row, out TeamResult team)
        {
            return _page.TryGetRow(row, out team, out _);
        }
    }
}
