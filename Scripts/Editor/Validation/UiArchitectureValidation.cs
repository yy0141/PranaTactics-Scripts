using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

using PranaTactics.UI;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// UIのPrefab境界、Viewの配置とシリアライズ参照を検証します。
    /// </summary>
    public static class UiArchitectureValidation
    {
        /// <summary>
        /// 開いているシーンを変更せず、画面と部品の構造を確認します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/UI Architecture")]
        public static void Validate()
        {
            var failures = new List<string>();
            string[] paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/UI/Screens", "Assets/Prefabs/UI/Parts" })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            foreach (string path in paths)
            {
                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (root == null)
                {
                    failures.Add(path + ": Prefabを読み込めません。");
                    continue;
                }

                ValidateRoot(root, path, failures);
                ValidateReferences(root, path, failures);
            }

            if (failures.Count > 0)
            {
                throw new InvalidOperationException(string.Join("\n", failures));
            }

            Debug.Log($"UI Architecture: {paths.Length} Prefabs passed.");
        }

        /// <summary>
        /// 画面と部品のViewが各Prefabのルートに存在することを確認します。
        /// </summary>
        private static void ValidateRoot(GameObject root, string path, List<string> failures)
        {
            if (path.StartsWith("Assets/Prefabs/UI/Screens/", StringComparison.Ordinal))
            {
                UiScreenRoot screen = root.GetComponent<UiScreenRoot>();
                if (screen == null || !screen.HasValidView())
                {
                    failures.Add(path + ": 画面ルートのViewが未設定です。");
                    return;
                }

                if (screen.Content == null || screen.Content.parent != root.transform)
                {
                    failures.Add(path + ": Contentを画面ルート直下へ配置してください。");
                }

                if (root.GetComponentsInChildren<Canvas>(true).Length == 0)
                {
                    failures.Add(path + ": Canvasがありません。");
                }
            }
            else if (!root.GetComponents<MonoBehaviour>().Any(component => component != null &&
                (component.GetType().Name.EndsWith("View", StringComparison.Ordinal) ||
                 component.GetType().Name.EndsWith("Preview", StringComparison.Ordinal))))
            {
                failures.Add(path + ": 部品ルートのViewがありません。");
            }
        }

        /// <summary>
        /// Missing Scriptと失われたUnityオブジェクト参照を検出します。
        /// </summary>
        private static void ValidateReferences(GameObject root, string path, List<string> failures)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject) > 0)
                {
                    failures.Add(path + ": Missing Script / " + child.name);
                }
            }

            foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (component == null)
                {
                    continue;
                }

                using var serialized = new SerializedObject(component);
                SerializedProperty property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference &&
                        property.objectReferenceValue == null && property.objectReferenceEntityIdValue != default)
                    {
                        failures.Add(path + ": " + component.GetType().Name + "." + property.propertyPath + " が参照切れです。");
                    }
                }
            }
        }
    }
}
