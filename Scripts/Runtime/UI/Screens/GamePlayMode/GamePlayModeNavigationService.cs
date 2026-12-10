using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.UI.Screens.GamePlayMode
{
    /// <summary>
    /// モード変更後の既存ロビー表示を更新します。
    /// </summary>
    public static class GamePlayModeNavigationService
    {
        /// <summary>
        /// 非表示の切り替えUIも含め、既存ロビーのボタン表示を即時更新します。
        /// </summary>
        public static void RefreshLobbyButtons(bool isSoloPlay)
        {
            Scene lobby = SceneManager.GetSceneByName("LobbyScene");
            if (!lobby.IsValid() || !lobby.isLoaded)
            {
                return;
            }

            foreach (GameObject root in lobby.GetRootGameObjects())
            {
                foreach (SwitchPlayMode display in root.GetComponentsInChildren<SwitchPlayMode>(true))
                {
                    display.RefreshDisplay(isSoloPlay);
                }
            }
        }

    }
}
