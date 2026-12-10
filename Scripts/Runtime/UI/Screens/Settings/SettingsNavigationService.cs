using UnityEngine.SceneManagement;

using PranaTactics.GameFlow;
using PranaTactics.GameFlow.States;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// 設定メニューから既存ゲームフローへの接続を担当します。
    /// </summary>
    public sealed class SettingsNavigationService
    {
        public string SceneName => SceneManager.GetActiveScene().name;
        public bool IsSolo => GameFlowManager.Instance != null && GameFlowManager.Instance.IsSoloPlay;

        /// <summary>
        /// チュートリアルを開始します。
        /// </summary>
        public void OpenTutorial()
        {
            GameFlowManager.Instance?.ChangeState(new TutorialState());
        }

        /// <summary>
        /// 現在のゲーム状態の終了処理を経由してロビーへ戻ります。
        /// </summary>
        /// <remarks>
        /// チュートリアル中はスキップ処理を経由し、次回のタイトルで再度開始しないよう履歴を保存します。
        /// </remarks>
        public void ReturnToLobby()
        {
            GameFlowManager gameFlow = GameFlowManager.Instance;
            if (gameFlow == null)
            {
                return;
            }

            if (gameFlow.CurrentState is TutorialState tutorial)
            {
                tutorial.Skip();
                return;
            }

            gameFlow.ChangeState(new LobbyState());
        }
    }
}
