using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Editor.Capture
{
    /// <summary>
    /// 兵装プロフィール用の撮影シーンを開き、通常ゲームと分離したWindowsビルドを作成します。
    /// </summary>
    public sealed class PranamCaptureTools : IProcessSceneWithReport
    {
        /// <summary>
        /// 専用撮影シーンのパスです。
        /// </summary>
        private const string k_ScenePath = "Assets/Scenes/PranamCaptureScene.unity";

        /// <summary>
        /// 専用ビルドの実行中だけシーンの組み込みを許可します。
        /// </summary>
        private static bool s_isCaptureBuild;

        public int callbackOrder => 0;

        internal static string ScenePath => k_ScenePath;

        /// <summary>
        /// 未保存シーンを確認して撮影シーンを開きます。
        /// </summary>
        [MenuItem("Tools/Pranam Capture/Open Scene")]
        public static void OpenScene()
        {
            if (!EditorApplication.isPlaying && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(ScenePath);
            }
        }

        /// <summary>
        /// 必要な共通UIだけを含めたWindows向け撮影アプリを作成します。
        /// </summary>
        [MenuItem("Tools/Pranam Capture/Build Windows Capture Player")]
        public static void BuildCapturePlayer()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Playを停止してから撮影ビルドを作成してください。");
            }

            string output = EditorUtility.SaveFolderPanel("兵装撮影ビルドの出力先", "", "Pranam-Capture");
            if (string.IsNullOrWhiteSpace(output))
            {
                return;
            }

            BuildTo(output);
        }

        /// <summary>
        /// 指定フォルダーへ専用ビルドを作成します。
        /// </summary>
        public static void BuildTo(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                throw new ArgumentException("出力フォルダーを指定してください。", nameof(output));
            }

            var options = new BuildPlayerOptions
            {
                scenes = new[]
                {
                    ScenePath,
                    "Assets/Scenes/GameplayUIScene.unity",
                    "Assets/Scenes/MacroPhaseUIScene.unity",
                    "Assets/Scenes/SettingsUIScene.unity"
                },
                locationPathName = Path.Combine(output, "Pranam-Capture.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { "PRANAM_CAPTURE" }
            };
            s_isCaptureBuild = true;
            try
            {
                BuildReport report = GamePlayerBuild.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new BuildFailedException("兵装撮影ビルドに失敗しました。Build Reportを確認してください。");
                }

                Debug.Log($"兵装撮影ビルド: {options.locationPathName}");
            }
            finally
            {
                s_isCaptureBuild = false;
            }
        }

        /// <summary>
        /// 専用シーンを通常ビルドへ混入させないように検証します。
        /// </summary>
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null && scene.path == ScenePath && !s_isCaptureBuild)
            {
                throw new BuildFailedException("PranamCaptureSceneはTools/Pranam Captureから専用ビルドを作成してください。");
            }
        }
    }
}
