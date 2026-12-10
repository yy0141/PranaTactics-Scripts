using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PranaTactics.Editor.Pranam
{
    /// <summary>
    /// Optionの兵装データを既存のTriggerラベルへ登録します。
    /// </summary>
    [InitializeOnLoad]
    public sealed class OptionPranamDataRegistration : AssetPostprocessor, IPreprocessBuildWithReport
    {
        /// <summary>
        /// 既存のOption兵装と同じ配置場所です。
        /// </summary>
        private static readonly string[] s_dataPaths =
        {
            "Assets/Datas/TriggerAssets/Option/Decoy.asset",
            "Assets/Datas/TriggerAssets/Option/EnhancedRadar.asset",
            "Assets/Datas/TriggerAssets/Option/Hopper.asset",
            "Assets/Datas/TriggerAssets/Option/Accelerate.asset"
        };
        public int callbackOrder => -10;

        /// <summary>
        /// Editorの設定読み込み後に登録します。
        /// </summary>
        static OptionPranamDataRegistration()
        {
            EditorApplication.delayCall += Register;
        }

        /// <summary>
        /// 初回インポートとデータ更新後に登録を再確認します。
        /// </summary>
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (System.Array.Exists(s_dataPaths, path => System.Array.IndexOf(imported, path) >= 0))
            {
                EditorApplication.delayCall -= Register;
                EditorApplication.delayCall += Register;
            }
        }

        /// <summary>
        /// Addressablesの既存グループとラベルを利用して兵装を読み込み対象へ追加します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Pranam/Register Option Data")]
        public static void Register()
        {
            foreach (string path in s_dataPaths)
            {
                RegisterData(path);
            }
        }

        /// <summary>
        /// 一つのOption兵装を既存のAddressables設定へ登録します。
        /// </summary>
        private static void RegisterData(string path)
        {
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (settings == null || settings.DefaultGroup == null || string.IsNullOrEmpty(guid))
            {
                return;
            }
            AddressableAssetEntry entry = settings.FindAssetEntry(guid);
            if (entry != null && entry.labels.Contains("Trigger"))
            {
                return;
            }
            if (entry == null)
            {
                entry = settings.CreateOrMoveEntry(guid, settings.DefaultGroup);
            }
            entry.SetLabel("Trigger", true, true);
            settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryModified, entry, true);
            AssetDatabase.SaveAssetIfDirty(entry.parentGroup);
            AssetDatabase.SaveAssetIfDirty(settings);
        }

        /// <summary>
        /// 専用ビルドを含め、ビルド前にも登録漏れを防ぎます。
        /// </summary>
        public void OnPreprocessBuild(BuildReport report)
        {
            Register();
        }
    }
}
