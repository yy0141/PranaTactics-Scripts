using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// 元画面を保持して編成シーンを開き、選択中のステージへそのまま戻します。
    /// </summary>
    public static class SoloFormationNavigation
    {
        public static string ReturnSceneName { get; private set; } = "LobbyScene";
        public static bool IsLoading { get; private set; }
        public static int SelectedMember { get; private set; }
        public static bool CanReturnToStageSelect => ReturnSceneName == "SoloStageSelectScene" &&
            SceneManager.GetSceneByName("SoloStageSelectScene").isLoaded;

        /// <summary>
        /// ドメイン再読み込みを省略しても、前回再生の遷移状態を持ち越しません。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            ReturnSceneName = "LobbyScene";
            IsLoading = false;
            SelectedMember = 0;
        }

        /// <summary>
        /// 専用シーンだけを追加で読み込み、入力切り替え先として有効化します。
        /// </summary>
        public static async void Open(string returnScene, int member = 0)
        {
            if (IsLoading || SceneManager.GetSceneByName("SoloFormationScene").isLoaded)
            {
                return;
            }

            IsLoading = true;
            ReturnSceneName = returnScene;
            SelectedMember = Mathf.Clamp(member, 0, 3);
            try
            {
                AsyncOperation operation = UiSceneNavigation.LoadAdditive("SoloFormationScene");
                while (operation != null && !operation.isDone)
                {
                    await Task.Yield();
                }

                Scene scene = SceneManager.GetSceneByName("SoloFormationScene");
                if (scene.IsValid() && scene.isLoaded)
                {
                    UiSceneNavigation.Activate(scene);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// 保持しているステージ選択を再開し、編成シーンだけを閉じてステージやページを維持します。
        /// </summary>
        public static async void ReturnToStageSelect()
        {
            Scene formation = SceneManager.GetSceneByName("SoloFormationScene");
            if (IsLoading || !CanReturnToStageSelect || !formation.isLoaded || SceneManager.GetActiveScene() != formation)
            {
                return;
            }

            IsLoading = true;
            try
            {
                UiSceneNavigation.Activate(SceneManager.GetSceneByName("SoloStageSelectScene"));
                AsyncOperation operation = UiSceneNavigation.Unload(formation);
                if (operation == null)
                {
                    throw new InvalidOperationException("編成画面を閉じられませんでした。");
                }

                while (!operation.isDone)
                {
                    await Task.Yield();
                }
            }
            catch (Exception exception)
            {
                if (formation.IsValid() && formation.isLoaded)
                {
                    UiSceneNavigation.Activate(formation);
                }

                Debug.LogException(exception);
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
