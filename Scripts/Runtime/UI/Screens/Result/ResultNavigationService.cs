using System;

using PranaTactics.GameFlow;
using PranaTactics.GameFlow.States;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// リザルトから既存の終了処理を経由して遷移します。
    /// </summary>
    public sealed class ResultNavigationService
    {
        /// <summary>
        /// 画面が有効な間に、プレイ方式に対応する遷移先へ戻ります。
        /// </summary>
        public void Return(ReturnAfterResultProcess process, Func<bool> isAlive)
        {
            GameFlowManager flow = GameFlowManager.Instance;
            bool stages = flow.HasSelectedSoloStage;
            process.Execute(() =>
            {
                if (isAlive() && flow != null)
                {
                    flow.ChangeState(stages ? (GameState)new SoloStageSelectState() : new LobbyState());
                }
            });
        }
    }
}
