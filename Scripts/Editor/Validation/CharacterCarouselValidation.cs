using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

using PranaTactics.UI;
using PranaTactics.UI.Interaction;
using PranaTactics.UI.Screens;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// キャラクター一覧の表示枠再利用、ロール絞り込みとスクロール範囲を検証します。
    /// </summary>
    public static class CharacterCarouselValidation
    {
        /// <summary>
        /// 現在のシーンを変更せず、表示と入力の境界条件を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Character Carousel %&F8")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                Validate(scene, 18, 6);
                Validate(scene, 14, 9);
                Validate(scene, 14, 5);
                Validate(scene, 3, 6);
                Validate(scene, 1, 6);
                Validate(scene, 0, 6);
                ValidateSoloSlotRoot(scene, true);
                ValidateSoloSlotRoot(scene, false);
                ValidateTileBorder(scene);
                ValidateIconHover(scene);
                Debug.Log("Character Carousel validation passed: role filters, bounded scrolling, independent selection and pooled icons.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// ソロ画面の通常Transformの表示枠と非表示の予備枠を矩形へ包めることを確認します。
        /// </summary>
        private static void ValidateSoloSlotRoot(Scene scene, bool isActive)
        {
            var container = new GameObject("Solo Slot Validation", typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(container, scene);
            var root = new GameObject("Character Slot");
            root.transform.SetParent(container.transform, false);
            root.transform.localPosition = new Vector3(110, -60, 0);
            root.transform.localScale = Vector3.one * 0.8f;
            var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
            RectTransform backgroundRect = background.GetComponent<RectTransform>();
            backgroundRect.SetParent(root.transform, false);
            backgroundRect.sizeDelta = Vector2.one * 200.0f;
            root.SetActive(isActive);

            RectTransform wrapper = (RectTransform)typeof(SoloCharacterSelectionView)
                .GetMethod("CreateCarouselRoot", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { root.transform });
            Check(root.transform.parent == wrapper && backgroundRect.parent == root.transform,
                "アイコン枠を包む際に既存階層が変更されています。");
            Check(wrapper.sizeDelta == Vector2.one * 200.0f,
                "非表示の予備枠を含むアイコンの矩形サイズが不正です。");
            Check(wrapper.localPosition == new Vector3(110, -60, 0) &&
                wrapper.localScale == Vector3.one * 0.8f &&
                root.transform.localPosition == Vector3.zero && root.transform.localScale == Vector3.one,
                "表示枠の位置またはスケールが二重に適用されています。");
            Check(wrapper.gameObject.activeSelf == isActive && root.activeSelf,
                "予備枠の有効状態がキャラクター一覧から切り替えられません。");
            UnityEngine.Object.DestroyImmediate(container);
        }

        /// <summary>
        /// 表示枠数とキャラ数の組み合わせで絞り込みとスクロールバーを確認します。
        /// </summary>
        private static void Validate(Scene scene, int count, int visible)
        {
            var root = new GameObject("Carousel Validation", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(root, scene);
            RectTransform container = root.GetComponent<RectTransform>();
            container.sizeDelta = new Vector2(1000, 200);
            var items = new List<RectTransform>();
            var bindings = new Dictionary<int, int>();
            var characters = new List<UnitParams>();
            int selections = 0;
            bool canInteract = true;
            for (int index = 0; index < count; index++)
            {
                UnitParams character = ScriptableObject.CreateInstance<UnitParams>();
                typeof(UnitParams).GetField("_characterType", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(character, (UnitParams.CharacterType)(index % 6));
                characters.Add(character);
            }
            for (int slot = 0; slot < visible + 2; slot++)
            {
                var item = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                RectTransform rect = item.GetComponent<RectTransform>();
                rect.SetParent(container, false);
                rect.sizeDelta = new Vector2(100, 100);
                items.Add(rect);
            }

            CharacterRosterCarousel carousel = root.AddComponent<CharacterRosterCarousel>();
            IconData roleIcons = AssetDatabase.LoadAssetAtPath<IconData>("Assets/Datas/IconAssets/CharacterType.asset");
            Check(roleIcons != null, "共通のロールアイコンが見つかりません。");
            carousel.Initialize(items, characters, visible, 1000, 200, 800, Vector2.zero, null,
                role => roleIcons.GetSprite(role.ToString()),
                () => 100.0f,
                (slot, index) => bindings[slot] = index, index => selections++, () => canInteract);
            Check(selections == 0, "一覧の初期表示がキャラを選択しました。");
            int displayedCount = Mathf.Min(count, visible);
            float expectedWidth = displayedCount > 0 ? (displayedCount - 1) * 1000.0f / visible + 100.0f : 0;
            Check(Mathf.Approximately(Read<RectTransform>(carousel, "_navigation").rect.width, expectedWidth),
                "スクロールバーの幅がキャラアイコン列の実寸と一致していません。");
            if (displayedCount > 0)
            {
                float left = items[1].anchoredPosition.x - items[1].rect.width * items[1].localScale.x * 0.5f;
                float right = items[displayedCount].anchoredPosition.x
                    + items[displayedCount].rect.width * items[displayedCount].localScale.x * 0.5f;
                Check(Mathf.Abs(left + right) < 0.001f, "キャラアイコン列が中央に配置されていません。");
                Check(Mathf.Approximately(Read<RectTransform>(carousel, "_viewport").rect.width, right - left),
                    "ドラッグ領域が先頭・末尾スロットの両端に一致していません。");
                RectTransform filters = Read<RectTransform>(carousel, "_filters");
                RectTransform viewport = Read<RectTransform>(carousel, "_viewport");
                Check(Mathf.Approximately(filters.anchoredPosition.x, viewport.anchoredPosition.x),
                    "ロール列とキャラ列の中央が一致していません。");
                Check(Mathf.Approximately(filters.rect.width, viewport.rect.width),
                    "ロール列の横幅がキャラ列の横幅と一致していません。");
                List<CharacterRoleFilterClick> roleButtons = Read<List<CharacterRoleFilterClick>>(carousel, "_roleButtons");
                RectTransform firstRole = (RectTransform)roleButtons[0].transform;
                RectTransform lastRole = (RectTransform)roleButtons[roleButtons.Count - 1].transform;
                Check(Mathf.Abs(firstRole.anchoredPosition.x - firstRole.rect.width * 0.5f + viewport.rect.width * 0.5f) < 0.001f &&
                    Mathf.Abs(lastRole.anchoredPosition.x + lastRole.rect.width * 0.5f - viewport.rect.width * 0.5f) < 0.001f,
                    "ロールタイルの左右端がキャラ列の左右端と一致していません。");
            }
            if (displayedCount > 1)
            {
                foreach (float spacing in new[] { -20.0f, 0.0f, 24.0f })
                {
                    carousel.SetIconSpacing(true, spacing);
                    float firstRight = items[1].anchoredPosition.x + items[1].rect.width * items[1].localScale.x * 0.5f;
                    float secondLeft = items[2].anchoredPosition.x - items[2].rect.width * items[2].localScale.x * 0.5f;
                    Check(Mathf.Abs(secondLeft - firstRight - spacing) < 0.001f,
                        "Icon Spacingが表示中のタイル間の余白へ反映されていません。");
                }

                carousel.SetIconSpacing(false, 0.0f);
                Check(Mathf.Approximately(items[2].anchoredPosition.x - items[1].anchoredPosition.x, 1000.0f / visible),
                    "余白の指定を解除した後、自動配置へ戻っていません。");
            }

            Scrollbar scrollbar = Read<Scrollbar>(carousel, "_scrollbar");
            Check(Read<List<CharacterRoleFilterClick>>(carousel, "_roleButtons").Count == 7,
                "すべてと6ロールのボタンが生成されていません。");
            ValidateRoleButtons(carousel, roleIcons);
            Check(scrollbar.interactable == (count > visible), "スクロールの操作可否が不正です。");
            Check(scrollbar.gameObject.activeSelf == (count > visible), "スクロールバーの表示条件が不正です。");
            if (count > visible)
            {
                Move(carousel, 0.5f);
                Check(Mathf.Approximately(scrollbar.value, 0.5f / (count - visible)),
                    "一覧の閲覧位置がバーへ反映されていません。");
                Check(Mathf.Approximately(scrollbar.size, visible / (float)count),
                    "つまみの大きさが表示割合に対応していません。");
                Move(carousel, -0.5f);
                Check(bindings[1] == 0 && Read<float>(carousel, "_position") == 0,
                    "先頭を越えて一覧が循環しています。");
                Move(carousel, count * 100 + 2.0f);
                Check(bindings[1] == count - visible && scrollbar.value == 1,
                    "末尾を越えて一覧が循環しています。");
                typeof(CharacterRosterCarousel).GetMethod("UpdateGesture", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(carousel, new object[] { new Vector2(-10000, 0), new Vector2(-10000, 0) });
                Check(Read<bool>(carousel, "_dragging"), "移動量がクリックと区別されていません。");
                Check(Read<float>(carousel, "_position") == count - visible,
                    "ドラッグで末尾を越えて移動しています。");
                Check(carousel.TryGetRelativeIndex(count - 1, 1, out int last) && last == count - 1,
                    "末尾で次の選択が先頭へ循環しています。");
                Check(carousel.TryGetRelativeIndex(0, -1, out int first) && first == 0,
                    "先頭で前の選択が末尾へ循環しています。");
            }
            else
            {
                int active = 0;
                foreach (RectTransform item in items)
                {
                    active += item.gameObject.activeSelf ? 1 : 0;
                }

                Check(active == count, "少人数の一覧でキャラが重複しています。");
            }

            carousel.RefreshSelection();
            Check(selections == 0, "閲覧位置の変更でキャラ選択が変化しました。");
            ValidateFilters(carousel, characters, bindings, items, () => selections);
            canInteract = false;
            carousel.SetRoleFilter(UnitParams.CharacterType.Sniper);
            Check(Read<UnitParams.CharacterType?>(carousel, "_role") == null,
                "操作禁止中にロールが変更されています。");
            carousel.ReloadCharacters();
            Check(!scrollbar.interactable, "操作禁止中にバーが有効です。");
            UnityEngine.Object.DestroyImmediate(root);
            foreach (UnitParams character in characters)
            {
                UnityEngine.Object.DestroyImmediate(character);
            }
        }

        /// <summary>
        /// 9点アイコンの全件ボタン、ロール画像と一覧外の配置を確認します。
        /// </summary>
        private static void ValidateRoleButtons(CharacterRosterCarousel carousel, IconData roleIcons)
        {
            List<CharacterRoleFilterClick> buttons = Read<List<CharacterRoleFilterClick>>(carousel, "_roleButtons");
            Check(carousel.GetComponentsInChildren<Button>(true).Length == 0,
                "ロール選択にUnityのButtonコンポーネントが残っています。");
            foreach (CharacterRoleFilterClick click in buttons)
            {
                Check(click.CompareTag("UI") && click.GetComponent<MouseOverAlphaChanger>() != null,
                    "ロール選択が既存のUI入力とマウスオーバーに接続されていません。");
            }
            Check(buttons[0].GetComponentsInChildren<Image>().Length == 1 &&
                buttons[0].GetComponentInChildren<NineDotIconGraphic>() != null &&
                buttons[0].GetComponentsInChildren<TMPro.TMP_Text>().Length == 0,
                "すべてのボタンに9点アイコンがありません。");
            for (int index = 1; index < buttons.Count; index++)
            {
                Image[] images = buttons[index].GetComponentsInChildren<Image>();
                UnitParams.CharacterType role = (UnitParams.CharacterType)(index - 1);
                Check(images.Length == 2 && images[1].sprite != null &&
                    images[1].sprite == roleIcons.GetSprite(role.ToString()), "ロールボタンの画像が不正です。");
                Check(images[1].preserveAspect && !images[1].raycastTarget,
                    "ロール画像の縦横比またはクリック判定が不正です。");
                Check(buttons[index].GetComponentsInChildren<TMPro.TMP_Text>().Length == 0,
                    "アイコンのみのロールボタンに文字があります。");
            }

            RectTransform filters = Read<RectTransform>(carousel, "_filters");
            RectTransform viewport = Read<RectTransform>(carousel, "_viewport");
            RectTransform navigation = Read<RectTransform>(carousel, "_navigation");
            float minimumSpacing = Mathf.Min(Read<float>(carousel, "_roleButtonSpacing"),
                (filters.rect.width - buttons.Count) / (buttons.Count - 1));
            float expectedSize = Mathf.Min(100.0f,
                (filters.rect.width - minimumSpacing * (buttons.Count - 1)) / buttons.Count);
            Check(Mathf.Approximately(filters.rect.height, expectedSize),
                "ロールボタンの指定サイズとキャラ列の横幅が反映されていません。");
            Check(Mathf.Approximately(buttons[1].GetComponentsInChildren<Image>()[1].rectTransform.rect.height, expectedSize * 0.9f),
                "ロール画像がボタンに合わせて拡大されていません。");
            Check(filters.anchoredPosition.y + filters.rect.yMin * filters.localScale.y >
                viewport.anchoredPosition.y + viewport.rect.yMax, "ロール列がキャラ一覧と重なっています。");
            Check(Mathf.Approximately(viewport.rect.height, 168.0f), "ロール列が一覧の高さを消費しています。");
            Check(navigation.anchoredPosition.y + navigation.rect.yMax <
                viewport.anchoredPosition.y + viewport.rect.yMin, "スクロールバーがキャラ一覧と重なっています。");
            Vector2 originalBarPosition = navigation.anchoredPosition;
            Vector2 originalViewportPosition = viewport.anchoredPosition;
            Vector2 originalViewportSize = viewport.sizeDelta;
            foreach (float offset in new[] { -30.0f, 20.0f, 0.0f })
            {
                carousel.SetScrollbarYOffset(offset);
                Check(Mathf.Abs(navigation.anchoredPosition.y - originalBarPosition.y - offset) < 0.001f,
                    "スクロールバーのY位置調整が反映されていません。");
                Check(viewport.anchoredPosition == originalViewportPosition && viewport.sizeDelta == originalViewportSize,
                    "スクロールバーのY位置調整でキャラ一覧の配置が変わっています。");
            }

            carousel.SetScrollbarHeight(24.0f);
            Check(Mathf.Approximately(navigation.rect.height, 24.0f) && Mathf.Approximately(viewport.rect.height, 160.0f),
                "スクロールバーの高さ設定が一覧へ反映されていません。");
            Check(navigation.anchoredPosition.y + navigation.rect.yMax <
                viewport.anchoredPosition.y + viewport.rect.yMin, "高さ変更後にスクロールバーが一覧と重なっています。");
            carousel.SetScrollbarHeight(16.0f);
            Color activeColor = buttons[0].GetComponent<Image>().color;
            MouseOverAlphaChanger allHover = buttons[0].GetComponent<MouseOverAlphaChanger>();
            Check(!allHover.enabled, "初期選択中の「すべて」にホバーが有効です。");
            ((IMouseOver)allHover).Enter();
            Check(buttons[0].GetComponent<Image>().color == activeColor,
                "初期選択中のロールがホバーによって変色しています。");
            MouseOverAlphaChanger attackerHover = buttons[1].GetComponent<MouseOverAlphaChanger>();
            Check(attackerHover.enabled, "未選択のロールにホバーが有効になっていません。");
            ((IMouseOver)attackerHover).Enter();
            carousel.SetRoleFilter(UnitParams.CharacterType.Attacker);
            Check(!attackerHover.enabled && allHover.enabled,
                "選択変更後のロールのホバー有効状態が不正です。");
            ((IMouseOver)attackerHover).Enter();
            Check(buttons[1].GetComponent<Image>().color == activeColor,
                "ホバー中に選択したロールの表示が復元されていません。");
            Check(buttons[1].GetComponent<Image>().color == activeColor &&
                buttons[0].GetComponent<Image>().color != activeColor,
                "ロール切り替え時に背景の選択表示が移動していません。");
            carousel.SetRoleFilter(null);
        }

        /// <summary>
        /// 全ロールの絞り込み、少人数と空の一覧、元の表示順への復元を確認します。
        /// </summary>
        private static void ValidateFilters(CharacterRosterCarousel carousel, List<UnitParams> characters,
            Dictionary<int, int> bindings, List<RectTransform> items, Func<int> selections)
        {
            RectTransform filters = Read<RectTransform>(carousel, "_filters");
            Vector2 initialFilterSize = filters.sizeDelta;
            Vector2 initialFilterPosition = filters.anchoredPosition;
            List<CharacterRoleFilterClick> roleButtons = Read<List<CharacterRoleFilterClick>>(carousel, "_roleButtons");
            Vector2 initialButtonSize = ((RectTransform)roleButtons[0].transform).sizeDelta;
            foreach (UnitParams.CharacterType role in Enum.GetValues(typeof(UnitParams.CharacterType)))
            {
                carousel.SetRoleFilter(role);
                Check(filters.sizeDelta == initialFilterSize && filters.anchoredPosition == initialFilterPosition,
                    "ロール絞り込みによってロール列の幅または中央位置が変わっています。");
                foreach (CharacterRoleFilterClick button in roleButtons)
                {
                    Check(((RectTransform)button.transform).sizeDelta == initialButtonSize,
                        "ロール絞り込みによってロールアイコンの大きさが変わっています。");
                }
                List<int> filtered = Read<List<int>>(carousel, "_filteredIndices");
                int expectedCount = characters.FindAll(character => character.Type == role).Count;
                Check(filtered.Count == expectedCount, "絞り込み後の件数が不正です。");
                Check(Read<Scrollbar>(carousel, "_scrollbar").gameObject.activeSelf ==
                    (expectedCount > Read<int>(carousel, "_visibleCount")),
                    "絞り込み後のスクロールバーの表示条件が不正です。");
                Check(Read<float>(carousel, "_position") == 0, "絞り込み後に先頭へ戻っていません。");
                for (int slot = 0; slot < items.Count; slot++)
                {
                    if (items[slot].gameObject.activeSelf)
                    {
                        Check(characters[bindings[slot]].Type == role, "別ロールのキャラが表示されています。");
                    }
                }

                Check(selections() == 0, "絞り込みで選択が変更されています。");
                Check(carousel.TryGetRelativeIndex(-1, 1, out int first) == (expectedCount > 0),
                    "空の一覧から選択できています。");
                if (expectedCount > 0)
                {
                    Check(first == filtered[0], "絞り込み後の選択先が元データの番号と一致しません。");
                }
            }

            carousel.SetRoleFilter(null);
            List<int> all = Read<List<int>>(carousel, "_filteredIndices");
            Check(all.Count == characters.Count, "すべてに戻した後の件数が不正です。");
            Check(Read<Scrollbar>(carousel, "_scrollbar").gameObject.activeSelf ==
                (characters.Count > Read<int>(carousel, "_visibleCount")),
                "すべてに戻した後のスクロールバーの表示条件が不正です。");
            for (int index = 0; index < all.Count; index++)
            {
                Check(all[index] == index, "すべてに戻した後の表示順が変わっています。");
            }
        }

        /// <summary>
        /// 枠線が背景と独立し、中央を塗らないことを太さごとに確認します。
        /// </summary>
        private static void ValidateTileBorder(Scene scene)
        {
            var root = new GameObject("Tile Border Validation", typeof(RectTransform), typeof(Image));
            SceneManager.MoveGameObjectToScene(root, scene);
            root.GetComponent<RectTransform>().sizeDelta = new Vector2(100, 80);
            Image background = root.GetComponent<Image>();
            background.color = new Color(1, 0, 0, 0.1f);
            Color originalBackground = background.color;
            TileBorderGraphic border = TileBorderGraphic.Create(root.transform);
            Check(border.GetComponent<CanvasRenderer>() != null,
                "枠線にCanvasRendererがありません。");
            Check(TileBorderGraphic.Create(root.transform) == border && border.canvasRenderer != null,
                "再利用する枠線の描画依存が不足しています。");
            border.color = Color.cyan;
            var mesh = new Mesh();
            try
            {
                foreach (float thickness in new[] { 0.0f, 1.0f, 8.0f, 500.0f })
                {
                    border.Thickness = Vector2.one * thickness;
                    using (var vertices = new VertexHelper())
                    {
                        typeof(TileBorderGraphic).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(border, new object[] { vertices });
                        Check(vertices.currentVertCount == (thickness > 0 ? 16 : 0),
                            "枠線が四辺だけで構成されていません。");
                        mesh.Clear();
                        vertices.FillMesh(mesh);
                    }

                    Vector3[] points = mesh.vertices;
                    int[] triangles = mesh.triangles;
                    for (int index = 0; index < triangles.Length; index += 3)
                    {
                        Vector3 first = points[triangles[index]];
                        Vector3 second = points[triangles[index + 1]];
                        Vector3 third = points[triangles[index + 2]];
                        float minX = Mathf.Min(first.x, Mathf.Min(second.x, third.x));
                        float maxX = Mathf.Max(first.x, Mathf.Max(second.x, third.x));
                        float minY = Mathf.Min(first.y, Mathf.Min(second.y, third.y));
                        float maxY = Mathf.Max(first.y, Mathf.Max(second.y, third.y));
                        Check(!(minX <= 0 && maxX >= 0 && minY <= 0 && maxY >= 0),
                            "枠線メッシュがタイル中央を塗りつぶしています。");
                    }

                    Check(background.color == originalBackground, "枠線の変更が背景色へ影響しています。");
                    Check(!border.raycastTarget, "枠線がクリック判定を遮っています。");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// ホバー状態の出入りと操作遮断が、設定色を変更せずに反映されることを確認します。
        /// </summary>
        private static void ValidateIconHover(Scene scene)
        {
            var root = new GameObject("Character Hover Validation", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            SceneManager.MoveGameObjectToScene(root, scene);
            Image background = root.GetComponent<Image>();
            background.color = new Color(0.2f, 0.4f, 0.6f, 0.3f);
            Color original = background.color;
            CanvasGroup group = root.GetComponent<CanvasGroup>();
            var target = new GameObject("Hover Target", typeof(RectTransform));
            target.transform.SetParent(root.transform, false);
            CharacterRosterIconHover hover = target.AddComponent<CharacterRosterIconHover>();
            bool canHover = true;
            hover.Initialize(group, () => canHover);
            var state = new MouseOverState(target, hover);
            try
            {
                state.Enter();
                Check(group.alpha < 1.0f && background.color == original,
                    "ホバーが表示されない、または背景色を書き換えています。");
                hover.SetSelected(true);
                Check(group.alpha == 1.0f, "選択した直後にホバーが解除されません。");
                state.Update();
                Check(group.alpha == 1.0f, "選択中のキャラにホバーが適用されています。");
                hover.SetSelected(false);
                Check(group.alpha < 1.0f, "未選択へ戻ったキャラにホバーが反映されません。");
                canHover = false;
                state.Update();
                Check(group.alpha == 1.0f, "操作遮断時にホバーが残っています。");
                canHover = true;
                state.Update();
                Check(group.alpha < 1.0f, "操作再開後にホバーが反映されません。");
                state.Exit();
                Check(group.alpha == 1.0f && background.color == original,
                    "ポインターが外れた後に通常表示へ戻っていません。");
                Check(target.GetComponent<ClickBehaviorBase>() == null && target.GetComponent<Button>() == null,
                    "ホバー領域がドラッグやクリックを独自に確定しています。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// ドラッグ中の任意の閲覧位置を検証します。
        /// </summary>
        private static void Move(CharacterRosterCarousel carousel, float position)
        {
            typeof(CharacterRosterCarousel).GetField("_position", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(carousel, position);
            typeof(CharacterRosterCarousel).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(carousel, null);
        }

        /// <summary>
        /// 実際の表示と入力に使用する内部状態を読み取ります。
        /// </summary>
        private static T Read<T>(CharacterRosterCarousel carousel, string name)
        {
            return (T)typeof(CharacterRosterCarousel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(carousel);
        }

        /// <summary>
        /// 不正な結果を検証失敗として報告します。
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
