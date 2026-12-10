using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.UI;
using PranaTactics.UI.Interaction;
using PranaTactics.UI.Screens;
using PranaTactics.Unit;

namespace PranaTactics.Editor
{
    /// <summary>
    /// 開いているソロキャラ選択シーンに、保存されない選択UIのプレビューを表示します。
    /// </summary>
    [InitializeOnLoad]
    internal static class SoloCharacterSelectionPreview
    {
        /// <summary>
        /// シーンごとのプレビューと更新間隔を保持します。
        /// </summary>
        private static readonly Dictionary<SoloCharacterSelectionView, Preview> s_previews = new();
        private static double s_nextRefreshTime;

        static SoloCharacterSelectionPreview()
        {
            EditorApplication.update += Refresh;
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            EditorApplication.quitting += Clear;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneClosing += OnSceneClosing;
            Undo.undoRedoPerformed += Clear;
            EditorApplication.projectChanged += Clear;
        }

        /// <summary>
        /// Inspectorの設定変更を検出してプレビューを更新します。
        /// </summary>
        private static void Refresh()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.timeSinceStartup < s_nextRefreshTime)
            {
                return;
            }

            s_nextRefreshTime = EditorApplication.timeSinceStartup + 0.25;
            SoloCharacterSelectionView[] views = UnityEngine.Object.FindObjectsByType<SoloCharacterSelectionView>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (SoloCharacterSelectionView removed in s_previews.Keys.Where(view => view == null || !views.Contains(view)).ToArray())
            {
                s_previews[removed].Dispose();
                s_previews.Remove(removed);
            }

            foreach (SoloCharacterSelectionView view in views)
            {
                if (EditorUtility.IsPersistent(view) || !view.gameObject.scene.IsValid() || !view.gameObject.scene.isLoaded)
                {
                    continue;
                }

                var serialized = new SerializedObject(view);
                SerializedProperty icons = serialized.FindProperty("_icons");
                if (icons.arraySize == 0 ||
                    icons.GetArrayElementAtIndex(0).objectReferenceValue is not CharacterSelectIcon icon ||
                    icon.transform.parent.parent is not RectTransform container)
                {
                    continue;
                }

                string settings = EditorJsonUtility.ToJson(view) + EditorJsonUtility.ToJson(container) + container.rect;
                if (s_previews.TryGetValue(view, out Preview existing) && existing.Settings == settings)
                {
                    continue;
                }

                existing?.Dispose();
                s_previews.Remove(view);
                var preview = new Preview(settings);
                try
                {
                    preview.Build(view);
                    s_previews.Add(view, preview);
                    SceneView.RepaintAll();
                }
                catch (Exception exception)
                {
                    preview.Dispose();
                    Debug.LogException(exception, view);
                    s_nextRefreshTime = EditorApplication.timeSinceStartup + 5.0;
                }
            }
        }

        /// <summary>
        /// プレビューを破棄し、シーンの元の有効状態を復元します。
        /// </summary>
        private static void Clear()
        {
            foreach (Preview preview in s_previews.Values)
            {
                preview.Dispose();
            }

            s_previews.Clear();
        }

        /// <summary>
        /// 再生状態を切り替える前に編集用オブジェクトを除去します。
        /// </summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            Clear();
        }

        /// <summary>
        /// 保存されるシーンには元の表示枠だけを残します。
        /// </summary>
        private static void OnSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
        {
            Clear();
        }

        /// <summary>
        /// シーン終了前に元の表示状態を復元します。
        /// </summary>
        private static void OnSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            Clear();
        }

        /// <summary>
        /// 元の表示枠を保持し、Runtimeと同じ一覧を編集用に構築します。
        /// </summary>
        private sealed class Preview : IDisposable
        {
            /// <summary>
            /// 一時表示のルートと復元対象です。
            /// </summary>
            private GameObject _root;
            private GameObject _source;
            private bool _sourceWasActive;

            public string Settings { get; }

            public Preview(string settings)
            {
                Settings = settings;
            }

            /// <summary>
            /// ソロ画面の配置設定で、Runtimeと同じ一覧とタイル表示を構築します。
            /// </summary>
            public void Build(SoloCharacterSelectionView view)
            {
                var settings = new SerializedObject(view);
                var icon = (CharacterSelectIcon)settings.FindProperty("_icons").GetArrayElementAtIndex(0).objectReferenceValue;
                Transform template = icon.transform.parent;
                RectTransform container = (RectTransform)template.parent;
                _source = container.gameObject;
                _sourceWasActive = _source.activeSelf;
                _root = new GameObject("Solo Character Selection Editor Preview", typeof(RectTransform));
                RectTransform root = _root.GetComponent<RectTransform>();
                root.SetParent(container.parent, false);
                root.anchorMin = container.anchorMin;
                root.anchorMax = container.anchorMax;
                root.pivot = container.pivot;
                root.sizeDelta = container.sizeDelta;
                root.anchoredPosition3D = container.anchoredPosition3D;
                root.localRotation = container.localRotation;
                root.localScale = container.localScale;
                _root.layer = container.gameObject.layer;
                int slots = Mathf.Max(1, settings.FindProperty("_slotsPerPage").intValue);
                float thickness = settings.FindProperty("_characterBorderThickness").floatValue;
                float areaWidth = settings.FindProperty("_iconAreaWidth").floatValue;
                areaWidth = areaWidth > 0.0f ? areaWidth : container.rect.width;
                float scale = Mathf.Min(1.0f, Mathf.Min(areaWidth / slots / 214.0f, container.rect.height / 200.0f));
                scale *= Mathf.Max(0.01f, settings.FindProperty("_iconScale").floatValue);
                Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(template);
                Vector2 tileSize = template is RectTransform rect ? rect.rect.size : new Vector2(
                    Mathf.Max(1.0f, bounds.size.x + Mathf.Abs(bounds.center.x) * 2.0f),
                    Mathf.Max(1.0f, bounds.size.y + Mathf.Abs(bounds.center.y) * 2.0f));
                var roots = new List<RectTransform>();
                var images = new List<Image>();
                var gradients = new List<TileBackgroundGradient>();
                var borders = new List<TileBorderGraphic>();
                for (int slot = 0; slot < slots + 2; slot++)
                {
                    RectTransform tile = CreateRect("Character Tile", root);
                    tile.sizeDelta = tileSize;
                    tile.localScale = Vector3.one * scale;
                    tile.gameObject.AddComponent<Image>().raycastTarget = false;
                    gradients.Add(tile.gameObject.AddComponent<TileBackgroundGradient>());
                    RectTransform portrait = CreateRect("Portrait", tile);
                    portrait.anchorMin = Vector2.zero;
                    portrait.anchorMax = Vector2.one;
                    portrait.sizeDelta = Vector2.zero;
                    Image image = portrait.gameObject.AddComponent<Image>();
                    image.preserveAspect = true;
                    images.Add(image);
                    borders.Add(TileBorderGraphic.Create(tile));
                    roots.Add(tile);
                }

                List<UnitParams> characters = AssetDatabase.FindAssets("t:UnitParams", new[] { "Assets/Datas/CharacterAssets" })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<UnitParams>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(character => character != null && character.CanUsePlayer).OrderBy(character => character.UnitName).ToList();
                IconData[] roleIcons = AssetDatabase.FindAssets("t:IconData")
                    .Select(guid => AssetDatabase.LoadAssetAtPath<IconData>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(data => data != null).ToArray();
                var font = ((TMPro.TMP_Text)settings.FindProperty("_role").objectReferenceValue).font;
                CharacterRosterCarousel carousel = _root.AddComponent<CharacterRosterCarousel>();
                carousel.Initialize(roots, characters, slots, areaWidth, container.rect.height,
                    areaWidth, container.rect.center, font,
                    role => roleIcons.Select(data => data.GetSprite(role.ToString())).FirstOrDefault(sprite => sprite != null),
                    () => settings.FindProperty("_roleButtonSize").floatValue,
                    (slot, index) =>
                    {
                        bool selected = index == 0;
                        carousel.SetIconSelected(slot, selected);
                        images[slot].sprite = characters[index].ProfileSelectionSprite != null
                            ? characters[index].ProfileSelectionSprite : characters[index].GameplaySprite;
                        images[slot].enabled = images[slot].sprite != null;
                        gradients[slot].SetGradient(Color(settings, selected ? "_selectedCharacterBackgroundColor" : "_unselectedCharacterBackgroundColor"),
                            Color(settings, selected ? "_selectedCharacterBackgroundEndColor" : "_unselectedCharacterBackgroundEndColor"),
                            settings.FindProperty("_characterBackgroundAngle").floatValue);
                        borders[slot].color = Color(settings, selected ? "_selectedCharacterBorderColor" : "_unselectedCharacterBorderColor");
                        borders[slot].enabled = thickness > 0.0f;
                        borders[slot].Thickness = new Vector2(thickness / Mathf.Max(0.01f, roots[slot].localScale.x),
                            thickness / Mathf.Max(0.01f, roots[slot].localScale.y));
                    }, index => { }, () => false);
                carousel.SetScrollbarHeight(settings.FindProperty("_scrollbarHeight").floatValue);
                carousel.SetScrollbarYOffset(settings.FindProperty("_scrollbarYOffset").floatValue);
                carousel.SetRoleTileStyle(Color(settings, "_unselectedRoleBackgroundColor"), Color(settings, "_selectedRoleBackgroundColor"),
                    Color(settings, "_roleIconColor"), Color(settings, "_unselectedRoleBorderColor"), Color(settings, "_selectedRoleBorderColor"),
                    settings.FindProperty("_roleBorderThickness").floatValue, thickness, settings.FindProperty("_roleIconSpacing").floatValue);
                carousel.SetIconSpacing(settings.FindProperty("_useCustomIconSpacing").boolValue,
                    settings.FindProperty("_iconSpacing").floatValue);
                carousel.RefreshSelection();
                foreach (Transform child in _root.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
                }

                _source.SetActive(false);
            }

            /// <summary>
            /// 親と同じレイヤーにプレビュー用の矩形を作成します。
            /// </summary>
            private static RectTransform CreateRect(string name, Transform parent)
            {
                var child = new GameObject(name, typeof(RectTransform));
                child.layer = parent.gameObject.layer;
                RectTransform rect = child.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                return rect;
            }

            /// <summary>
            /// 指定されたInspector項目の色を読み取ります。
            /// </summary>
            private static Color Color(SerializedObject settings, string name)
            {
                return settings.FindProperty(name).colorValue;
            }

            /// <summary>
            /// 複製オブジェクトを破棄し、元の表示枠の有効状態を復元します。
            /// </summary>
            public void Dispose()
            {
                if (_source != null)
                {
                    _source.SetActive(_sourceWasActive);
                }

                if (_root != null)
                {
                    UnityEngine.Object.DestroyImmediate(_root);
                }
            }
        }
    }
}
