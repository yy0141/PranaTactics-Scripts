using PranaTactics.GameFlow;
using PranaTactics.GameFlow.States;
using PranaTactics.Match.Solo.Stages;

namespace PranaTactics.UI.Screens.SoloStageSelect
{
    /// <summary>
    /// ステージ選択の入力から、既存のGameFlowによる出撃とHOMEへの復帰を実行します。
    /// </summary>
    public sealed class SoloStageNavigationService
    {
        private readonly GameFlowManager _flow;

        public bool IsAvailable => _flow != null;
        public bool IsChanging { get; private set; }
        public SoloStageSession Session => _flow != null ? _flow.SoloStages : null;

        /// <summary>
        /// 既存の試合進行を保持し、UIへの依存を持ち込みません。
        /// </summary>
        public SoloStageNavigationService(GameFlowManager flow)
        {
            _flow = flow;
        }

        /// <summary>
        /// 従来の進行状態へ移り、失敗時は再操作できるようにします。
        /// </summary>
        public void Navigate(bool shouldBegin, int selectedIndex)
        {
            IsChanging = true;
            try
            {
                if (shouldBegin)
                {
                    _flow.SoloStages.Select(selectedIndex);
                    _flow.ChangeState(new GameplayState());
                }
                else
                {
                    _flow.ClearSoloStageSelection();
                    _flow.ChangeState(new LobbyState());
                }
            }
            catch
            {
                IsChanging = false;
                throw;
            }
        }
    }
}
