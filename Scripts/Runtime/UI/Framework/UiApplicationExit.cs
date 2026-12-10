using System;
using UnityEngine;

namespace PranaTactics.UI
{
    /// <summary>
    /// アプリ終了の要求を実行環境へ渡します。
    /// </summary>
    public static class UiApplicationExit
    {
        public static event Action ExitRequested;

        /// <summary>
        /// Editor拡張が接続されている場合は委譲し、ビルドではアプリを終了します。
        /// </summary>
        public static void Request()
        {
            if (ExitRequested != null)
            {
                ExitRequested.Invoke();
            }
            else
            {
                Application.Quit();
            }
        }
    }
}
