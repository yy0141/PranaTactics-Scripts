using UnityEngine.SceneManagement;

using PranaTactics.GameFlow;
using PranaTactics.GameFlow.States;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロ選択を既存のゲームフローへ接続します。
    /// </summary>
    public static class SoloCharacterNavigationService
    {
        /// <summary>
        /// 準備状態を解除してステージ選択へ戻ります。
        /// </summary>
        public static void ReturnToStages(SoloCharacterSelectUIManager selection)
        {
            selection.CancelConfirmation();
            if (GameFlowManager.Instance != null)
            {
                GameFlowManager.Instance.ChangeState(new SoloStageSelectState());
            }
            else
            {
                UiSceneNavigation.LoadSingle("SoloStageSelectScene");
            }
        }
    }
}
