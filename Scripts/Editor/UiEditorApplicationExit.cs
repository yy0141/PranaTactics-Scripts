using UnityEditor;

using PranaTactics.UI;

namespace PranaTactics.Editor
{
    /// <summary>
    /// ゲーム内の終了操作をEditorの再生終了へ接続します。
    /// </summary>
    [InitializeOnLoad]
    public static class UiEditorApplicationExit
    {
        /// <summary>
        /// ドメイン再読み込み時にEditor側の終了処理を登録します。
        /// </summary>
        static UiEditorApplicationExit()
        {
            UiApplicationExit.ExitRequested += OnExitRequested;
        }

        /// <summary>
        /// 明示的な終了操作で再生を停止します。
        /// </summary>
        private static void OnExitRequested()
        {
            EditorApplication.isPlaying = false;
        }
    }
}
