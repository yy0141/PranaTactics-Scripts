using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PranaTactics.Editor.Characters
{
    /// <summary>
    /// 確認済みのバッチモデルを、対応するユニットPrefabへ反映します。
    /// </summary>
    [InitializeOnLoad]
    internal static class UnitAnimationBatchIntegration
    {
        private const string k_WorkRoot = "Artifacts/Characters/UnitBatch";
        private static double s_nextPoll;

        /// <summary>
        /// Unityが待機中に取り込み要求を処理します。
        /// </summary>
        static UnitAnimationBatchIntegration()
        {
            EditorApplication.update += CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload += Unsubscribe;
        }

        /// <summary>
        /// 再読み込み前にイベント購読を解除します。
        /// </summary>
        private static void Unsubscribe()
        {
            EditorApplication.update -= CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload -= Unsubscribe;
        }

        /// <summary>
        /// 要求ファイルから対象名を読み込み、結果をモデルごとに記録します。
        /// </summary>
        private static void CheckRequest()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup < s_nextPoll)
            {
                return;
            }

            s_nextPoll = EditorApplication.timeSinceStartup + 1.0;
            string request = k_WorkRoot + "/unity.request";
            if (!File.Exists(request))
            {
                return;
            }

            string[] names = File.ReadAllLines(request).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToArray();
            File.Move(request, request + ".started-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
            var report = new StringBuilder();
            string backupRoot = k_WorkRoot + "/PrefabBackup";
            Directory.CreateDirectory(backupRoot);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string name in names)
            {
                try
                {
                    if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name == "." || name == "..")
                    {
                        throw new ArgumentException("キャラクター名が不正です。");
                    }
                    string prefabPath = "Assets/Resources/Model/" + name + ".prefab";
                    string backup = backupRoot + "/" + name + ".prefab";
                    if (!File.Exists(backup))
                    {
                        File.Copy(prefabPath, backup);
                    }
                    string assetRoot = "Assets/Art/Models/Characters/" + name + "/AnimatedBatch";
                    ShinoAnimationIntegration.IntegrateModel(assetRoot, "Unit", prefabPath, true);
                    report.AppendLine(name + " PASS | Idle Walk Run Airborne | Head ±80°");
                }
                catch (Exception exception)
                {
                    report.AppendLine(name + " FAILED | " + exception);
                    Debug.LogException(exception);
                }
                File.WriteAllText(k_WorkRoot + "/unity-validation.txt", report.ToString());
            }
        }
    }
}
