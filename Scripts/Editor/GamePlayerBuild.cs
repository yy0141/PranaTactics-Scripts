using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Settings;
#if !EOS_DISABLE
using PlayEveryWare.EpicOnlineServices;
using PranaTactics.Networking.EOS;
#endif

namespace PranaTactics.Editor
{
    /// <summary>
    /// ビルド設定に応じてPlayerのEOS依存を除外します。
    /// </summary>
    internal sealed class GamePlayerBuild : BuildPlayerProcessor, IPreprocessBuildWithReport, IProcessSceneWithReport,
        IPostprocessBuildWithReport
    {
        private const string k_SettingsPath = "Assets/Resources/GameBuildSettings.asset";
        private const string k_EosDefine = "EOS_DISABLE";
        private const string k_EosPackagePath = "Packages/com.playeveryware.eos/";
        private const string k_EosStreamingPath = "Assets/StreamingAssets/EOS";
        private const string k_EosVersionPath = "Assets/Resources/eosPluginVersion.asset";
        private const string k_StagingPath = "Library/PranaSoloBuildEos";
        private const string k_DefineSnapshotPath = k_StagingPath + "/Defines.json";
        private const string k_SteamHelperAssembly = "com.playeveryware.eos-Editor.steam.utility.dll";

        private static bool s_excludeEos;

        public static bool IsExcludingEos => s_excludeEos;
        public override int callbackOrder => int.MaxValue;

        [Serializable]
        private sealed class DefineSnapshot
        {
            public BuildTargetGroup TargetGroup;
            public string Symbols;
        }

        [Serializable]
        private sealed class ScriptingAssemblies
        {
            public string[] names;
            public int[] types;
        }

        /// <summary>
        /// 通常のBuildとBuild And Runにビルド設定を適用します。
        /// </summary>
        [InitializeOnLoadMethod]
        private static void Register()
        {
            BuildPlayerWindow.RegisterBuildPlayerHandler(BuildFromWindow);
            EditorApplication.delayCall += RestoreEosAssets;
        }

        /// <summary>
        /// エディターの標準ビルド処理をEOSの除外範囲内で実行します。
        /// </summary>
        private static void BuildFromWindow(BuildPlayerOptions options)
        {
            Run(options, prepared => BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(prepared));
        }

        /// <summary>
        /// スクリプトからのビルドにもエディターと同じビルド設定を適用します。
        /// </summary>
        internal static BuildReport BuildPlayer(BuildPlayerOptions options)
        {
            BuildReport report = null;
            Run(options, prepared => report = BuildPipeline.BuildPlayer(prepared));
            return report;
        }

        /// <summary>
        /// PlayerだけにEOSの無効化を適用し、成否にかかわらず元のアセットを復元します。
        /// </summary>
        private static void Run(BuildPlayerOptions options, Action<BuildPlayerOptions> build)
        {
            RestoreEosAssets();
            if (!IsSoloBuild())
            {
                build(options);
                return;
            }

            s_excludeEos = true;
            try
            {
                string[] defines = options.extraScriptingDefines ?? Array.Empty<string>();
                if (Array.IndexOf(defines, k_EosDefine) < 0)
                {
                    Array.Resize(ref defines, defines.Length + 1);
                    defines[^1] = k_EosDefine;
                }
                options.extraScriptingDefines = defines;
                DisableSdkBuildCallbacks(options.target);

                foreach (PluginImporter importer in PluginImporter.GetAllImporters())
                {
                    if (importer.assetPath.StartsWith(k_EosPackagePath, StringComparison.OrdinalIgnoreCase))
                    {
                        importer.SetIncludeInBuildDelegate(_ => !s_excludeEos);
                    }
                }

                build(options);
            }
            finally
            {
                s_excludeEos = false;
                RestoreEosAssets();
            }
        }

        /// <summary>
        /// SDKが参照するターゲット設定へも一時的に無効化シンボルを適用します。
        /// </summary>
        /// <remarks>
        /// SDKのEditorコールバックはPlayerの追加シンボルを参照せず、独自に配布物を追加します。
        /// </remarks>
        private static void DisableSdkBuildCallbacks(BuildTarget buildTarget)
        {
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(buildTarget);
            NamedBuildTarget target = NamedBuildTarget.FromBuildTargetGroup(group);
            string symbols = PlayerSettings.GetScriptingDefineSymbols(target);
            if (symbols.Split(';').Contains(k_EosDefine))
            {
                return;
            }

            Directory.CreateDirectory(k_StagingPath);
            File.WriteAllText(k_DefineSnapshotPath, JsonUtility.ToJson(new DefineSnapshot
            {
                TargetGroup = group,
                Symbols = symbols
            }));
            PlayerSettings.SetScriptingDefineSymbols(target,
                string.IsNullOrEmpty(symbols) ? k_EosDefine : symbols + ";" + k_EosDefine);
        }

        /// <summary>
        /// EOSが残る経路からのソロ専用ビルドを停止します。
        /// </summary>
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            if (IsSoloBuild() && !s_excludeEos)
            {
                throw new BuildFailedException("ソロ専用ビルドには、UnityのBuild画面またはGamePlayerBuild.BuildPlayerを使用してください。");
            }
        }

        /// <summary>
        /// SDKのビルド前処理が参照した後に、Playerへ自動収録されるEOSファイルを退避します。
        /// </summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            if (!s_excludeEos)
            {
                return;
            }

            Directory.CreateDirectory(k_StagingPath);
            AssetDatabase.ReleaseCachedFileHandles();
            MoveDirectoryIfPresent(k_EosStreamingPath, Path.Combine(k_StagingPath, "EOS"));
            MoveFileIfPresent(k_EosStreamingPath + ".meta", Path.Combine(k_StagingPath, "EOS.meta"));
            MoveFileIfPresent(k_EosVersionPath, Path.Combine(k_StagingPath, "eosPluginVersion.asset"));
            MoveFileIfPresent(k_EosVersionPath + ".meta", Path.Combine(k_StagingPath, "eosPluginVersion.asset.meta"));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>
        /// ビルド対象のシーンからEOSを起動するコンポーネントと設定参照を取り除きます。
        /// </summary>
        public void OnProcessScene(Scene scene, BuildReport report)
        {
#if !EOS_DISABLE
            if (report == null || !s_excludeEos)
            {
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (EosOnlineService service in root.GetComponentsInChildren<EosOnlineService>(true))
                {
                    UnityEngine.Object.DestroyImmediate(service);
                }
                foreach (EOSManager manager in root.GetComponentsInChildren<EOSManager>(true))
                {
                    UnityEngine.Object.DestroyImmediate(manager);
                }
            }
#endif
        }

        /// <summary>
        /// SDKの無効化シンボルに対応していない未使用のSteam補助DLLを、デスクトップの配布物から除きます。
        /// </summary>
        public void OnPostprocessBuild(BuildReport report)
        {
            if (!s_excludeEos)
            {
                return;
            }

            BuildFile[] files = report.GetFiles();
            string helperPath = files.Select(file => file.path)
                .FirstOrDefault(path => Path.GetFileName(path) == k_SteamHelperAssembly);
            if (!string.IsNullOrEmpty(helperPath))
            {
                RemoveSteamHelper(helperPath);
            }

            foreach (BuildFile file in files)
            {
                if (IsEosOutput(file.path) && File.Exists(file.path))
                {
                    throw new BuildFailedException($"ソロ専用ビルドにEOSファイルが含まれています: {file.path}");
                }
            }

            if (report.summary.platform == BuildTarget.StandaloneWindows ||
                report.summary.platform == BuildTarget.StandaloneWindows64)
            {
                ValidateWindowsOutput(report.summary.outputPath);
            }
        }

        /// <summary>
        /// 未使用の補助DLLとPlayer側の読み込み登録を削除します。
        /// </summary>
        private static void RemoveSteamHelper(string helperPath)
        {
            string dataPath = Path.GetDirectoryName(Path.GetDirectoryName(helperPath));
            string manifestPath = Path.Combine(dataPath, "ScriptingAssemblies.json");
            if (!File.Exists(manifestPath))
            {
                throw new BuildFailedException("EOSの補助DLLを登録するPlayerのアセンブリ一覧が見つかりません。");
            }

            ScriptingAssemblies assemblies = JsonUtility.FromJson<ScriptingAssemblies>(File.ReadAllText(manifestPath));
            if (assemblies?.names == null || assemblies.types == null || assemblies.names.Length != assemblies.types.Length)
            {
                throw new BuildFailedException("Playerのアセンブリ一覧を読み取れません。");
            }

            int index = Array.IndexOf(assemblies.names, k_SteamHelperAssembly);
            if (index >= 0)
            {
                assemblies.names = assemblies.names.Where((_, position) => position != index).ToArray();
                assemblies.types = assemblies.types.Where((_, position) => position != index).ToArray();
                File.WriteAllText(manifestPath, JsonUtility.ToJson(assemblies));
            }

            File.Delete(helperPath);
        }

        /// <summary>
        /// オンライン版と同じ出力先を使用した際に、以前の配布物が混在していないか検証します。
        /// </summary>
        private static void ValidateWindowsOutput(string outputPath)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            string dataPath = Path.Combine(folder, Path.GetFileNameWithoutExtension(outputPath) + "_Data");
            if (Directory.Exists(Path.Combine(dataPath, "StreamingAssets", "EOS")) ||
                Directory.EnumerateFiles(folder).Any(IsEosOutput) ||
                (Directory.Exists(dataPath) && Directory.EnumerateFiles(dataPath, "*", SearchOption.AllDirectories).Any(IsEosOutput)))
            {
                throw new BuildFailedException("ビルド先にEOSファイルが残っています。空の出力先を指定してください。");
            }
        }

        /// <summary>
        /// 配布物のパスからEOSパッケージ固有のファイルを識別します。
        /// </summary>
        private static bool IsEosOutput(string path)
        {
            string name = Path.GetFileName(path);
            return name.StartsWith("EOS", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("libEOSSDK", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("com.Epic.OnlineServices", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("com.playeveryware.eos", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("DynamicLibraryLoaderHelper", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("libDynamicLibraryLoaderHelper", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("GfxPluginNativeRender-", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("xaudio2_9redist.dll", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// キャッシュを介さずビルド時点の設定アセットを読み取ります。
        /// </summary>
        private static bool IsSoloBuild()
        {
            GameBuildSettings settings = AssetDatabase.LoadAssetAtPath<GameBuildSettings>(k_SettingsPath);
            return settings != null && new SerializedObject(settings).FindProperty("_soloOnly").boolValue;
        }

        /// <summary>
        /// ビルドやエディターが中断された場合も、退避したファイルを元の場所へ戻します。
        /// </summary>
        private static void RestoreEosAssets()
        {
            if (s_excludeEos || !Directory.Exists(k_StagingPath))
            {
                return;
            }

            if (File.Exists(k_DefineSnapshotPath))
            {
                DefineSnapshot snapshot = JsonUtility.FromJson<DefineSnapshot>(File.ReadAllText(k_DefineSnapshotPath));
                PlayerSettings.SetScriptingDefineSymbols(
                    NamedBuildTarget.FromBuildTargetGroup(snapshot.TargetGroup), snapshot.Symbols);
                File.Delete(k_DefineSnapshotPath);
            }

            MoveDirectoryIfPresent(Path.Combine(k_StagingPath, "EOS"), k_EosStreamingPath);
            MoveFileIfPresent(Path.Combine(k_StagingPath, "EOS.meta"), k_EosStreamingPath + ".meta");
            MoveFileIfPresent(Path.Combine(k_StagingPath, "eosPluginVersion.asset"), k_EosVersionPath);
            MoveFileIfPresent(Path.Combine(k_StagingPath, "eosPluginVersion.asset.meta"), k_EosVersionPath + ".meta");
            Directory.Delete(k_StagingPath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>
        /// 退避と復元で存在するディレクトリだけを移動します。
        /// </summary>
        private static void MoveDirectoryIfPresent(string source, string destination)
        {
            if (Directory.Exists(source))
            {
                Directory.Move(source, destination);
            }
        }

        /// <summary>
        /// 退避と復元で存在するファイルだけを移動します。
        /// </summary>
        private static void MoveFileIfPresent(string source, string destination)
        {
            if (File.Exists(source))
            {
                File.Move(source, destination);
            }
        }
    }
}
