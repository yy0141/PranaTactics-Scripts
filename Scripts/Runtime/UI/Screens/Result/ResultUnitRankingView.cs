using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.Match.Results;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// 全Unitを撃破数、与ダメージ、被ダメージで順位付けして操作側の内訳を表示します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultUnitRankingView : MonoBehaviour
    {
        /// <summary>
        /// 戦績の表示行です。
        /// </summary>
        [SerializeField]
        private UnitRow[] _rows;
        private ResultUnitRankingPresenter _presenter;

        /// <summary>
        /// 括弧付きの数値に合わせた文字サイズ設定を適用済みかどうかです。
        /// </summary>
        private bool _hasConfiguredStats;

        public string RangeLabel => _presenter?.RangeLabel ?? "—";

        /// <summary>
        /// 更新時も閲覧中の一覧位置を保持します。
        /// </summary>
        public void Bind(MatchResultSnapshot result)
        {
            if (!_hasConfiguredStats)
            {
                foreach (UnitRow row in _rows)
                {
                    ConfigureStatText(row.Kills);
                    ConfigureStatText(row.Dealt);
                    ConfigureStatText(row.Received);
                }

                _hasConfiguredStats = true;
            }

            _presenter ??= new ResultUnitRankingPresenter(_rows.Length);
            _presenter.Bind(result);
            RefreshRows();
        }

        /// <summary>
        /// 最後のUnitまで一覧を送ります。
        /// </summary>
        public void StepRows(int direction)
        {
            _presenter ??= new ResultUnitRankingPresenter(_rows.Length);
            _presenter.StepRows(direction);
            RefreshRows();
        }

        /// <summary>
        /// 同順位と各Unitの戦績を表示します。
        /// </summary>
        private void RefreshRows()
        {
            _presenter ??= new ResultUnitRankingPresenter(_rows.Length);
            for (int index = 0; index < _rows.Length; index++)
            {
                UnitRow row = _rows[index];
                bool exists = _presenter.TryGetRow(index, out UnitResult unit, out int rank);
                row.Root.SetActive(exists);
                if (!exists)
                {
                    continue;
                }
                Color tint = ResultTeamStyle.GetColor(unit.TeamId);
                row.Background.color = ResultTeamStyle.GetRowColor(unit.TeamId, unit.PlayerId == _presenter.LocalPlayerId);
                row.Accent.color = tint;
                row.Team.color = tint;
                row.Rank.text = $"{rank:00}";
                row.Team.text = ResultTeamStyle.GetName(unit.TeamId);
                row.Name.text = unit.Name;
                row.Role.text = unit.Role;
                row.Kills.text = ResultUnitRankingPresenter.FormatStat(unit.Kills, unit.PlayerKills, unit.HasPlayerBreakdown);
                row.Dealt.text = ResultUnitRankingPresenter.FormatStat(unit.DamageDealt, unit.PlayerDamageDealt, unit.HasPlayerBreakdown);
                row.Received.text = ResultUnitRankingPresenter.FormatStat(unit.DamageReceived, unit.PlayerDamageReceived, unit.HasPlayerBreakdown);
                row.Alive.text = unit.IsAlive ? "○" : "×";
                row.Alive.color = unit.IsAlive ? tint : new Color(0.49f, 0.56f, 0.59f);
            }
        }

        /// <summary>
        /// 括弧内の内訳も既存の戦績列に収まるよう文字サイズを自動調整します。
        /// </summary>
        private static void ConfigureStatText(TMP_Text text)
        {
            text.fontSizeMax = text.fontSize;
            text.fontSizeMin = Mathf.Min(12.0f, text.fontSize);
            text.enableAutoSizing = true;
            text.textWrappingMode = TextWrappingModes.NoWrap;
        }

        /// <summary>
        /// Unit戦績行のInspector参照です。
        /// </summary>
        [Serializable]
        private sealed class UnitRow
        {
            public GameObject Root;
            public Image Background;
            public Image Accent;
            public TMP_Text Rank;
            public TMP_Text Team;
            public TMP_Text Name;
            public TMP_Text Role;
            public TMP_Text Kills;
            public TMP_Text Dealt;
            public TMP_Text Received;
            public TMP_Text Alive;
        }
    }
}
