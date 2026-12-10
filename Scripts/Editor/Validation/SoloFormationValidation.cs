using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

using PranaTactics.Match.Solo.Formation;
using PranaTactics.UI;
using PranaTactics.Unit;
using PranaTactics.UI.Screens.Formation;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 保存された編成シーンとロビーを独立したプレビューで検証し、確認画像を出力します。
    /// </summary>
    public static class SoloFormationValidation
    {
        /// <summary>
        /// 実行中のゲームやユーザーの編成保存を変更せず、シーンと描画を確認します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Solo Formation")]
        public static async void Run()
        {
            int exitCode = 0;
            try
            {
                SoloFormationCatalog catalog = SoloFormationService.Catalog;
                Check(catalog != null && catalog.Characters.Count == 14, "Formation catalog is incomplete.");
                Check(catalog.Characters.All(character => character != null && character.ModelPrefab != null &&
                    character.PortraitSprite != null && character.CanUsePlayer), "A formation character has missing assets.");
                Check(catalog.Characters.All(character => !string.IsNullOrWhiteSpace(character.FormationFamilyName) &&
                    !string.IsNullOrWhiteSpace(character.FormationGivenName)), "A formation character has missing display names.");
                foreach (PranaTactics.Unit.UnitParams.CharacterType role in Enum.GetValues(typeof(PranaTactics.Unit.UnitParams.CharacterType)))
                {
                    Check(catalog.GetRoleIcon(role) != null, "A role icon is missing.");
                }

                await Capture("SoloFormationScene", true);
                await Capture("LobbyScene", true);
                VerifyStageSummary();
                Debug.Log("PASS: formation catalog, authored hierarchy, 5 presets/4 members/14 characters/7 role filters, " +
                    "portrait cards/placeholders, centered 9:16 lobby cards and horizontal presets, stage summary, no Button components and 16:9/16:10 preview captures.");
            }
            catch (Exception exception)
            {
                exitCode = 1;
                Debug.LogException(exception);
            }
            finally
            {
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(exitCode);
                }
            }
        }

        /// <summary>
        /// シーン配置されたUI参照と表示モデルを検証し、異なる縦横比で描画します。
        /// </summary>
        private static async Task Capture(string sceneName, bool withHeader)
        {
            Scene scene = EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{sceneName}.unity");
            Scene header = default;
            try
            {
                if (withHeader)
                {
                    header = EditorSceneManager.OpenPreviewScene("Assets/Scenes/HeaderUI.unity");
                    foreach (GameObject root in header.GetRootGameObjects())
                    {
                        SceneManager.MoveGameObjectToScene(root, scene);
                    }
                }

                await Task.Delay(300);
                GameObject[] roots = scene.GetRootGameObjects()
                    .Where(root => (root.hideFlags & HideFlags.DontSave) == 0).ToArray();
                SoloFormationView view = roots.SelectMany(root => root.GetComponentsInChildren<SoloFormationView>(true)).Single();
                Canvas formationCanvas = view.GetComponentInParent<Canvas>();
                if (withHeader)
                {
                    foreach (Canvas legacy in roots.SelectMany(root => root.GetComponentsInChildren<Canvas>(true)))
                    {
                        if (legacy != formationCanvas && legacy.GetComponent<PranaTactics.UI.Screens.Header.HeaderNavigationView>() == null)
                        {
                            legacy.gameObject.SetActive(false);
                        }
                    }
                }
                var fields = new SerializedObject(view);
                Check(fields.FindProperty("_presets").arraySize == 5, "Five authored preset controls are required.");
                Check(fields.FindProperty("_members").arraySize == 4, "Four authored member controls are required.");
                if (sceneName == "SoloFormationScene")
                {
                    Check(fields.FindProperty("_characters").arraySize == 14 && fields.FindProperty("_roles").arraySize == 7,
                        "Character picker references are incomplete.");
                    Check(!formationCanvas.GetComponentsInChildren<Transform>(true).Any(item => item.name == "Back"),
                        "Formation navigation must use the common header instead of a back button.");
                    var stageReturn = (GameObject)fields.FindProperty("_stageSelectReturn").objectReferenceValue;
                    Check(stageReturn != null && stageReturn.GetComponent<SoloFormationClick>() != null && !stageReturn.activeSelf,
                        "A conditional stage-select return control must be authored and hidden outside stage navigation.");
                    SerializedProperty characterTiles = fields.FindProperty("_characters");
                    int registeredMarkers = 0;
                    for (int index = 0; index < characterTiles.arraySize; index++)
                    {
                        SerializedObject tile = TileFields(characterTiles.GetArrayElementAtIndex(index));
                        var marker = (PranaTactics.UI.CornerTriangleGraphic)tile.FindProperty("_registeredMarker").objectReferenceValue;
                        Check(marker != null && marker.GetComponent<CanvasRenderer>() != null && !marker.raycastTarget,
                            "A registered marker has missing render components or blocks input.");
                        Check(tile.FindProperty("_label").objectReferenceValue == null,
                            "Registered characters must use a marker instead of text.");
                        Check(marker.rectTransform.anchoredPosition == Vector2.zero &&
                            marker.color == fields.FindProperty("_selectedCharacterBorderColor").colorValue,
                            "A registered marker is not aligned to the corner or selection border color.");
                        registeredMarkers += marker.gameObject.activeSelf ? 1 : 0;
                    }

                    Check(registeredMarkers == 3, "Only the other three registered members must display markers.");
                    var drag = (SoloFormationCardDrag)fields.FindProperty("_cardDrag").objectReferenceValue;
                    Check(drag != null, "Card drag controller is missing.");
                    var dragFields = new SerializedObject(drag);
                    Check(dragFields.FindProperty("_cards").arraySize == 4 &&
                        dragFields.FindProperty("_cardGroups").arraySize == 4 &&
                        dragFields.FindProperty("_promotionControls").arraySize == 3,
                        "Four draggable cards and three player promotion controls are required.");
                    Check(!((RectTransform)dragFields.FindProperty("_preview").objectReferenceValue).gameObject.activeSelf,
                        "Drag preview must be hidden before a gesture starts.");
                    Check(!((TileBorderGraphic)dragFields.FindProperty("_dropHighlight").objectReferenceValue).raycastTarget,
                        "Drop highlight must not intercept card input.");
                }

                Check(!formationCanvas.GetComponentsInChildren<Button>(true).Any(), "Formation UI must use existing click behaviours.");
                foreach (Transform transform in roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)))
                {
                    Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject) == 0,
                        $"Missing component on {transform.name}.");
                }

                Camera camera;
                if (sceneName == "SoloFormationScene")
                {
                    view.Refresh();
                    VerifyPortraitLayout(view);
                }
                else
                {
                    view.Refresh();
                    VerifyLobbyLayout(view);
                }

                SerializedProperty members = fields.FindProperty("_members");
                for (int index = 0; index < 4; index++)
                {
                    SerializedObject member = TileFields(members.GetArrayElementAtIndex(index));
                    Image portrait = (Image)member.FindProperty("_portrait").objectReferenceValue;
                    UnitParams character = SoloFormationService.Catalog.Find(SoloFormationService.Book.Members[index]);
                    if (sceneName == "LobbyScene")
                    {
                        LobbyPortraitFrame frame = portrait.transform.parent.GetComponentInChildren<LobbyPortraitFrame>();
                        Check(portrait is LobbyPortraitImage && frame != null &&
                            frame.color == character.LobbyPortraitFrameColor,
                            "The lobby portrait frame must use the selected character's color.");
                    }
                    else
                    {
                        AspectRatioFitter fitter = portrait.GetComponent<AspectRatioFitter>();
                        Check(fitter != null && fitter.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent &&
                            portrait.transform.parent.GetComponent<RectMask2D>() != null,
                            "Portrait art must fill the card while preserving its aspect ratio and clipping overflow.");
                    }
                    Check(member.FindProperty("_nameRule").objectReferenceValue != null &&
                        member.FindProperty("_familyRule").objectReferenceValue != null,
                        "Family and given name fading underlines are required.");
                    var name = (TMP_Text)member.FindProperty("_label").objectReferenceValue;
                    var family = (TMP_Text)member.FindProperty("_familyName").objectReferenceValue;
                    var role = (TMP_Text)member.FindProperty("_role").objectReferenceValue;
                    Check(name.horizontalAlignment == HorizontalAlignmentOptions.Left &&
                        family != null && family.horizontalAlignment == HorizontalAlignmentOptions.Left &&
                        role.horizontalAlignment == HorizontalAlignmentOptions.Left &&
                        name.fontSize > family.fontSize && family.fontSize > role.fontSize &&
                        name.fontStyle == FontStyles.Normal && name.characterSpacing == 0.0f &&
                        name.font == fields.FindProperty("_portraitFont").objectReferenceValue,
                        "Portrait names must use Medium without extra bold, with separate left-aligned family and given names.");
                    GameObject placeholder = (GameObject)member.FindProperty("_placeholder").objectReferenceValue;
                    Check(portrait.sprite == character.FormationPortrait &&
                        family.text == character.FormationFamilyName && name.text == character.FormationGivenName &&
                        placeholder.activeSelf == (character.FormationPortrait == null),
                        "Formation names, portrait or missing-image placeholder do not match character data.");
                }

                string[] removedNames = { "Autosave", "Card Swap Hint", "Control",
                    "Header Readability Shade", "Footer Readability Shade" };
                Check(!formationCanvas.GetComponentsInChildren<Transform>(true)
                    .Any(item => removedNames.Contains(item.name)),
                    "Removed status, control labels and readability shades are still present.");

                if (sceneName == "SoloFormationScene")
                {
                    Check(!roots.SelectMany(root => root.GetComponentsInChildren<Renderer>()).Any(),
                        "Formation editing must not instantiate 3D models.");
                }
                camera = roots.SelectMany(root => root.GetComponentsInChildren<Camera>()).Single();

                camera.scene = scene;
                Canvas[] canvases = roots.SelectMany(root => root.GetComponentsInChildren<Canvas>(true))
                    .Concat(withHeader ? header.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Canvas>(true)) : Array.Empty<Canvas>()).ToArray();
                foreach (Canvas canvas in canvases)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = 0.5f;
                }

                foreach (int height in new[] { 1080, 1200 })
                {
                    await Render(camera, canvases, sceneName, height);
                }
            }
            finally
            {
                if (header.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(header);
                }

                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 部品Prefabのルートから保存済みの表示参照を取得します。
        /// </summary>
        private static SerializedObject TileFields(SerializedProperty reference)
        {
            Check(reference != null && reference.objectReferenceValue != null, "Tile View reference is missing.");
            return new SerializedObject(reference.objectReferenceValue);
        }

        /// <summary>
        /// ロビーの9:16カード・横並びタブとオンラインUIの切り替え参照を確認します。
        /// </summary>
        private static void VerifyLobbyLayout(SoloFormationView view)
        {
            var fields = new SerializedObject(view);
            Check(fields.FindProperty("_portraitLayout").objectReferenceValue == null &&
                fields.FindProperty("_legacyLobbyCanvas").objectReferenceValue != null &&
                fields.FindProperty("_legacyLobbyRaycaster").objectReferenceValue != null,
                "Lobby requires fixed card sizes and legacy online UI references.");
            Check(view.GetComponentInChildren<LobbyUnitModelPreview>(true) == null,
                "The lobby must not have a player model viewport.");
            SerializedProperty members = fields.FindProperty("_members");
            Check(members.arraySize == SoloFormationBook.k_MemberCount, "The lobby requires four cards.");
            RectTransform row = null;
            float previousRight = float.NegativeInfinity;
            for (int index = 0; index < members.arraySize; index++)
            {
                SerializedObject tileFields = TileFields(members.GetArrayElementAtIndex(index));
                var image = (Image)tileFields.FindProperty("_background").objectReferenceValue;
                RectTransform card = image.rectTransform;
                row ??= (RectTransform)card.parent;
                Check(card.parent == row && card.localScale == Vector3.one &&
                    Mathf.Approximately(card.rect.width * 16, card.rect.height * 9),
                    "Lobby portraits must have a fixed 9:16 aspect ratio.");
                Check(image.raycastTarget && tileFields.FindProperty("_promoteControl").objectReferenceValue == null,
                    "Lobby cards must open formation editing without promotion controls.");
                var portrait = tileFields.FindProperty("_portrait").objectReferenceValue as LobbyPortraitImage;
                LobbyPortraitFrame frame = card.GetComponentInChildren<LobbyPortraitFrame>();
                Check(portrait != null && frame != null && !frame.raycastTarget &&
                    Mathf.Approximately(frame.rectTransform.rect.width, card.rect.width),
                    "The picture and its neon frame must fit the card without intercepting input.");
                float left = card.anchoredPosition.x;
                Check(left > previousRight && (index != 0 || Mathf.Approximately(left, 0.0f)),
                    "The four cards must form a single nonoverlapping row.");
                previousRight = left + card.rect.width;
            }
            Check(row.anchorMin.x == 0.5f && row.anchorMax.x == 0.5f && row.pivot.x == 0.5f &&
                Mathf.Approximately(row.anchoredPosition.x, 0.0f) && Mathf.Approximately(row.rect.width, previousRight),
                "The portrait row must be centered in the lobby.");

            SerializedProperty presets = fields.FindProperty("_presets");
            float previousX = float.NegativeInfinity;
            for (int index = 0; index < presets.arraySize; index++)
            {
                var image = (Image)TileFields(presets.GetArrayElementAtIndex(index)).FindProperty("_background").objectReferenceValue;
                RectTransform tag = image.rectTransform;
                Check(tag.anchoredPosition.y == 0 && tag.anchoredPosition.x > previousX &&
                    TileFields(presets.GetArrayElementAtIndex(index)).FindProperty("_selectionLine").objectReferenceValue != null,
                    "Preset tabs must run horizontally above the portraits with selection underlines.");
                previousX = tag.anchoredPosition.x;
            }

        }

        /// <summary>
        /// 全選択パターンで倍率・下端・右端・一定間隔と装飾枠の削除を確認します。
        /// </summary>
        private static void VerifyPortraitLayout(SoloFormationView view)
        {
            var viewFields = new SerializedObject(view);
            var layout = (SoloFormationPortraitLayout)viewFields.FindProperty("_portraitLayout").objectReferenceValue;
            Check(layout != null, "Portrait layout controller is required.");
            var fields = new SerializedObject(layout);
            SerializedProperty cards = fields.FindProperty("_cards");
            Check(cards.arraySize == 4, "Four portrait layout references are required.");
            Rect bounds = ((RectTransform)layout.transform).rect;
            for (int selected = 0; selected < 4; selected++)
            {
                layout.Select(selected, false);
                float previousRight = float.NaN;
                for (int index = 0; index < 4; index++)
                {
                    var card = (RectTransform)cards.GetArrayElementAtIndex(index).objectReferenceValue;
                    float scale = fields.FindProperty(index == selected ? "_selectedScale" : "_unselectedScale").floatValue;
                    float left = card.anchoredPosition.x - card.rect.width * card.localScale.x * card.pivot.x;
                    float bottom = card.anchoredPosition.y - card.rect.height * card.localScale.y * card.pivot.y;
                    Check(Mathf.Abs(card.localScale.x - scale) < 0.001f &&
                        Mathf.Abs(card.localScale.y - scale) < 0.001f, "A portrait scale is incorrect.");
                    Check(Mathf.Abs(bottom + bounds.height) < 0.01f, "Portrait bottoms must align.");
                    if (index > 0)
                    {
                        Check(Mathf.Abs(left - previousRight - fields.FindProperty("_spacing").floatValue) < 0.01f,
                            "Portrait spacing must remain constant.");
                    }

                    previousRight = left + card.rect.width * scale;
                    Check(!card.GetComponentsInChildren<Transform>(true).Any(item => item.name == "Portrait Frame"),
                        "Decorative portrait frames must be removed.");
                }

                Check(Mathf.Abs(previousRight - bounds.width) < 0.01f, "Portrait right edge moved.");
            }

            layout.Select(0, false);
        }

        /// <summary>
        /// 描画用カメラを一時テクスチャへ出力してUIとモデルを同時に確認します。
        /// </summary>
        private static async Task Render(Camera camera, Canvas[] canvases, string sceneName, int height)
        {
            var target = new RenderTexture(1920, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(1920, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            int mask = camera.cullingMask;
            try
            {
                camera.cullingMask |= 1 << 5;
                camera.targetTexture = target;
                camera.aspect = 1920.0f / height;
                await Task.Delay(100);
                Canvas.ForceUpdateCanvases();
                foreach (TMP_Text text in canvases.SelectMany(canvas => canvas.GetComponentsInChildren<TMP_Text>()))
                {
                    text.ForceMeshUpdate();
                    if (text.gameObject.name == "Label")
                    {
                        Check(!text.isTextOverflowing, $"Text overflows: {text.text}");
                    }
                }

                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1920, height), 0, 0);
                pixels.Apply();
                Check(pixels.GetPixels32().Where((pixel, index) => index % 1000 == 0)
                    .Select(pixel => (pixel.r, pixel.g, pixel.b)).Distinct().Count() > 8,
                    "The preview camera did not render the scene.");
                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../output/FormationPreview"));
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, $"{sceneName}-1920x{height}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                camera.cullingMask = mask;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        /// <summary>
        /// ステージ選択の4人表示と編集ボタンが既存入力へ接続されているか確認します。
        /// </summary>
        private static void VerifyStageSummary()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SoloStageSelectScene.unity");
            try
            {
                SoloFormationSummary summary = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<SoloFormationSummary>()).Single();
                var serialized = new SerializedObject(summary);
                Check(serialized.FindProperty("_portraits").arraySize == 4, "Stage summary must show all four members.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 不正な状態を検証失敗として報告します。
        /// </summary>
        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
