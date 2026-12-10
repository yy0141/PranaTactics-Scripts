using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.UI;
using PranaTactics.UI.Interaction;
using PranaTactics.UI.Screens.CharacterProfile;
using PranaTactics.Unit;

namespace PranaTactics.Editor
{
    /// <summary>
    /// 開いているプロフィールシーンに、保存されない選択UIのプレビューを表示します。
    /// </summary>
    [InitializeOnLoad]
    internal static class CharacterProfileSelectionPreview
    {
        /// <summary>
        /// シーンごとのプレビューと更新間隔を保持します。
        /// </summary>
        private static readonly Dictionary<CharacterProfileView, Preview> s_previews = new();
        private static double s_nextRefreshTime;

        static CharacterProfileSelectionPreview()
        {
            EditorApplication.update += Refresh;
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            EditorApplication.quitting += Clear;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            EditorSceneManager.sceneClosing += OnSceneClosing;
            Undo.undoRedoPerformed += Clear;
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
            CharacterProfileView[] views = UnityEngine.Object.FindObjectsByType<CharacterProfileView>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (CharacterProfileView removed in s_previews.Keys.Where(view => view == null || !views.Contains(view)).ToArray())
            {
                s_previews[removed].Dispose();
                s_previews.Remove(removed);
            }

            foreach (CharacterProfileView view in views)
            {
                if (EditorUtility.IsPersistent(view) || !view.gameObject.scene.IsValid() || !view.gameObject.scene.isLoaded)
                {
                    continue;
                }

                view.RefreshSelectionLayout();
                var serialized = new SerializedObject(view);
                SerializedProperty thumbnails = serialized.FindProperty("_thumbnails");
                if (thumbnails.arraySize == 0)
                {
                    continue;
                }

                UnityEngine.Object thumbnail = thumbnails.GetArrayElementAtIndex(0).objectReferenceValue;
                if (thumbnail == null)
                {
                    continue;
                }

                var click = new SerializedObject(thumbnail).FindProperty("_click").objectReferenceValue as CharacterProfileClick;
                if (click == null)
                {
                    continue;
                }

                string settings = EditorJsonUtility.ToJson(view) + EditorJsonUtility.ToJson(click.transform.parent);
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
            /// 既存の画像枠を複製し、ロールとキャラの色・太さを反映します。
            /// </summary>
            public void Build(CharacterProfileView view)
            {
                var settings = new SerializedObject(view);
                var first = new SerializedObject(settings.FindProperty("_thumbnails").GetArrayElementAtIndex(0).objectReferenceValue);
                var sourceClick = (CharacterProfileClick)first.FindProperty("_click").objectReferenceValue;
                var sourceImage = (Image)first.FindProperty("_image").objectReferenceValue;
                var sourceSelection = (GameObject)first.FindProperty("_selection").objectReferenceValue;
                RectTransform container = (RectTransform)sourceClick.transform.parent;
                _source = container.gameObject;
                _sourceWasActive = _source.activeSelf;
                _root = new GameObject("Character Selection Editor Preview", typeof(RectTransform));
                RectTransform root = _root.GetComponent<RectTransform>();
                root.SetParent(container.parent, false);
                root.anchorMin = container.anchorMin;
                root.anchorMax = container.anchorMax;
                root.pivot = container.pivot;
                root.sizeDelta = container.sizeDelta;
                root.anchoredPosition = container.anchoredPosition;
                root.localScale = container.localScale;
                _root.layer = container.gameObject.layer;
                int slots = Mathf.Max(1, settings.FindProperty("_slotsPerPage").intValue);
                float spacing = settings.FindProperty("_iconSpacing").floatValue;
                float thickness = settings.FindProperty("_characterBorderThickness").floatValue;
                var roots = new List<RectTransform>();
                var images = new List<Image>();
                var gradients = new List<TileBackgroundGradient>();
                var outlines = new List<TileBorderGraphic>();
                Transform[] sourceTransforms = sourceClick.GetComponentsInChildren<Transform>(true);
                for (int slot = 0; slot < slots + 2; slot++)
                {
                    GameObject clone = UnityEngine.Object.Instantiate(sourceClick.gameObject, root);
                    Transform[] transforms = clone.GetComponentsInChildren<Transform>(true);
                    transforms[Array.IndexOf(sourceTransforms, sourceSelection.transform)].gameObject.SetActive(false);
                    images.Add(transforms[Array.IndexOf(sourceTransforms, sourceImage.transform)].GetComponent<Image>());
                    gradients.Add(clone.GetComponent<TileBackgroundGradient>() ?? clone.AddComponent<TileBackgroundGradient>());
                    TileBorderGraphic outline = TileBorderGraphic.Create(clone.transform);
                    outlines.Add(outline);
                    RectTransform rect = clone.GetComponent<RectTransform>();
                    float scale = Mathf.Min((container.rect.width / slots - spacing) / rect.rect.width,
                        Mathf.Max(24, container.rect.height - 32) / rect.rect.height);
                    rect.localScale = Vector3.one * Mathf.Max(0.01f, scale);
                    roots.Add(rect);
                }

                List<UnitParams> characters = AssetDatabase.FindAssets("t:UnitParams", new[] { "Assets/Datas/CharacterAssets" })
                    .Select(guid => AssetDatabase.LoadAssetAtPath<UnitParams>(AssetDatabase.GUIDToAssetPath(guid)))
                    .Where(character => character != null && character.CanUsePlayer).OrderBy(character => character.UnitName).ToList();
                var roleIcons = (IconData)settings.FindProperty("_roleIcons").objectReferenceValue;
                var font = ((TMPro.TMP_Text)settings.FindProperty("_role").objectReferenceValue).font;
                CharacterRosterCarousel carousel = _root.AddComponent<CharacterRosterCarousel>();
                carousel.Initialize(roots, characters, slots, container.rect.width - 24, container.rect.height,
                    container.rect.width - 24, container.rect.center, font,
                    role => roleIcons != null ? roleIcons.GetSprite(role.ToString()) : null,
                    () => settings.FindProperty("_roleButtonSize").floatValue,
                    (slot, index) =>
                    {
                        bool selected = index == 0;
                        carousel.SetIconSelected(slot, selected);
                        images[slot].sprite = characters[index].ProfileSelectionSprite;
                        images[slot].enabled = images[slot].sprite != null;
                        gradients[slot].SetGradient(Color(settings, selected ? "_selectedCharacterBackgroundColor" : "_unselectedCharacterBackgroundColor"),
                            Color(settings, selected ? "_selectedCharacterBackgroundEndColor" : "_unselectedCharacterBackgroundEndColor"),
                            settings.FindProperty("_characterBackgroundAngle").floatValue);
                        outlines[slot].color = Color(settings, selected ? "_selectedCharacterBorderColor" : "_unselectedCharacterBorderColor");
                        outlines[slot].enabled = thickness > 0;
                        outlines[slot].Thickness = new Vector2(thickness / Mathf.Max(0.01f, roots[slot].localScale.x),
                            thickness / Mathf.Max(0.01f, roots[slot].localScale.y));
                    }, index => { }, () => true);
                carousel.SetScrollbarHeight(settings.FindProperty("_scrollbarHeight").floatValue);
                carousel.SetScrollbarYOffset(settings.FindProperty("_scrollbarYOffset").floatValue);
                carousel.SetRoleTileStyle(Color(settings, "_unselectedRoleBackgroundColor"), Color(settings, "_selectedRoleBackgroundColor"),
                    Color(settings, "_roleIconColor"), Color(settings, "_unselectedRoleBorderColor"), Color(settings, "_selectedRoleBorderColor"),
                    settings.FindProperty("_roleBorderThickness").floatValue, thickness, settings.FindProperty("_roleIconSpacing").floatValue);
                carousel.RefreshSelection();
                foreach (Transform child in _root.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
                }

                _source.SetActive(false);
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
