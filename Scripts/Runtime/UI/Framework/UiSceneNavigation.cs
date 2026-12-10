using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.UI
{
    /// <summary>
    /// 重ねて開いた画面から遷移元へ復帰する共通処理です。
    /// </summary>
    public static class UiSceneNavigation
    {
        private static readonly HashSet<AsyncOperation> s_operations = new();

        public static bool IsChanging => s_operations.Count > 0;

        /// <summary>
        /// 画面の追加読み込みを共通の遷移状態へ登録します。
        /// </summary>
        public static AsyncOperation LoadAdditive(string sceneName)
        {
            return Track(SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive));
        }

        /// <summary>
        /// 画面の解放を共通の遷移状態へ登録します。
        /// </summary>
        public static AsyncOperation Unload(Scene scene)
        {
            return Track(SceneManager.UnloadSceneAsync(scene));
        }

        /// <summary>
        /// 読み込み済みの名前に対応する画面を解放します。
        /// </summary>
        public static AsyncOperation Unload(string sceneName)
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            return scene.IsValid() && scene.isLoaded ? Unload(scene) : null;
        }

        /// <summary>
        /// 既存の画面を入力と生成先のシーンとして有効化します。
        /// </summary>
        public static bool Activate(Scene scene)
        {
            return SceneManager.SetActiveScene(scene);
        }

        /// <summary>
        /// 保持できる画面がない場合の単独読み込みを実行します。
        /// </summary>
        public static void LoadSingle(string sceneName)
        {
            SceneManager.LoadScene(sceneName);
        }

        /// <summary>
        /// 実行中の処理だけを記録し、完了時に必ず入力遮断を解除します。
        /// </summary>
        private static AsyncOperation Track(AsyncOperation operation)
        {
            if (operation != null && !operation.isDone && s_operations.Add(operation))
            {
                operation.completed += OnCompleted;
            }

            return operation;
        }

        /// <summary>
        /// 対応する遷移だけを完了として扱います。
        /// </summary>
        private static void OnCompleted(AsyncOperation operation)
        {
            operation.completed -= OnCompleted;
            s_operations.Remove(operation);
        }

        /// <summary>
        /// ドメイン再読み込みを省略する場合も前回の遷移を持ち越しません。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            foreach (AsyncOperation operation in s_operations)
            {
                operation.completed -= OnCompleted;
            }

            s_operations.Clear();
        }

        /// <summary>
        /// 読み込み済みの遷移元を再利用し、閉じる画面だけを解放します。
        /// </summary>
        public static void Return(Scene source, string destination, string fallback = "LobbyScene")
        {
            Scene target = SceneManager.GetSceneByName(destination ?? fallback);
            if (!target.IsValid() || !target.isLoaded)
            {
                target = SceneManager.GetSceneByName(fallback);
            }

            if (target.IsValid() && target.isLoaded)
            {
                Activate(target);
                if (source.IsValid() && source.isLoaded && source != target)
                {
                    Unload(source);
                }
            }
            else
            {
                LoadSingle(fallback);
            }
        }
    }
}
