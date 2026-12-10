using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.UI.Screens.PranamProfile;

namespace PranaTactics.Pranam.Editor
{
    /// <summary>
    /// 兵装データの追加・削除・移動をプロフィールカタログへ反映します。
    /// </summary>
    [InitializeOnLoad]
    public sealed class PranamProfileRegistrySynchronizer : AssetPostprocessor, IPreprocessBuildWithReport
    {
        /// <summary>
        /// ビルドへ含める自動生成カタログの保存先です。
        /// </summary>
        private const string k_AssetPath = "Assets/Resources/UI/PranamProfileRegistry.asset";

        /// <summary>
        /// 遅延同期の重複登録を防ぎます。
        /// </summary>
        private static bool s_isQueued;

        public int callbackOrder => 0;

        /// <summary>
        /// スクリプトの再読み込み後に初期同期を予約します。
        /// </summary>
        static PranamProfileRegistrySynchronizer()
        {
            QueueSynchronization();
        }

        /// <summary>
        /// アセット操作が完了してからカタログを更新します。
        /// </summary>
        private static void QueueSynchronization()
        {
            if (s_isQueued)
            {
                return;
            }

            s_isQueued = true;
            EditorApplication.delayCall += Synchronize;
        }

        /// <summary>
        /// 全兵装の参照を安定した順序で収集し、変更時だけ保存します。
        /// </summary>
        [MenuItem("Prana Tactics/Pranam/Synchronize Profile Registry")]
        public static void Synchronize()
        {
            s_isQueued = false;

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                QueueSynchronization();
                return;
            }

            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            PranamData[] weapons = AssetDatabase.FindAssets("t:PranamData", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<PranamData>)
                .Where(weapon => weapon != null)
                .Distinct()
                .ToArray();
            PranamProfileRegistry registry = AssetDatabase.LoadAssetAtPath<PranamProfileRegistry>(k_AssetPath);

            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<PranamProfileRegistry>();
                AssetDatabase.CreateAsset(registry, k_AssetPath);
            }

            using var serialized = new SerializedObject(registry);
            SerializedProperty entries = serialized.FindProperty("_weapons");
            bool hasChanges = entries.arraySize != weapons.Length;

            if (!hasChanges)
            {
                for (int index = 0; index < weapons.Length; index++)
                {
                    if (entries.GetArrayElementAtIndex(index).objectReferenceValue != weapons[index])
                    {
                        hasChanges = true;
                        break;
                    }
                }
            }

            if (!hasChanges)
            {
                return;
            }

            entries.arraySize = weapons.Length;

            for (int index = 0; index < weapons.Length; index++)
            {
                entries.GetArrayElementAtIndex(index).objectReferenceValue = weapons[index];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(registry);
        }

        /// <summary>
        /// インポート完了時にデータの変更を検知します。
        /// </summary>
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (importedAssets.Concat(deletedAssets).Concat(movedAssets).Concat(movedFromAssetPaths)
                .Any(path => path != k_AssetPath && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)))
            {
                QueueSynchronization();
            }
        }

        /// <summary>
        /// ビルド開始前に最新の兵装一覧を確定します。
        /// </summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            Synchronize();
        }
    }
}
