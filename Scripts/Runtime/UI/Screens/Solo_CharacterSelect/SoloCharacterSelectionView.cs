using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.Core;
using PranaTactics.Pranam;
using PranaTactics.UI.Interaction;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロ専用画面のキャラクター紹介、兵装タブ、能力値と一覧送りを表示します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloCharacterSelectionView : MonoBehaviour
    {
        [SerializeField]
        private SoloCharacterSelectUIManager _selection;

        [SerializeField]
        private SoloCharacterModelViewport _modelViewport;

        /// <summary>
        /// キャラクターデータのソロ用背景を全面表示する画像です。
        /// </summary>
        [SerializeField]
        private Image _background;

        [SerializeField]
        private TMP_Text _role;

        [SerializeField]
        private TMP_Text _romanizedName;

        [SerializeField]
        private TMP_Text _introduction;

        [SerializeField]
        private CharacterSelectIcon[] _icons = Array.Empty<CharacterSelectIcon>();

        /// <summary>
        /// 1ページに並べるキャラクター表示枠の数です。
        /// </summary>
        [Min(1)]
        [Tooltip("1ページの表示枠数です。先頭のアイコンと背景を複製し、枠に収まらないキャラクターは前後の操作で表示します。")]
        [SerializeField]
        private int _slotsPerPage = 4;

        /// <summary>
        /// キャラクターアイコンを中央揃えで配置する横幅です。
        /// </summary>
        [Min(0.0f)]
        [Tooltip("アイコンを並べる横幅です。0の場合は親の横幅を使います。Canvasの基準解像度に対するUI単位で指定します。")]
        [SerializeField]
        private float _iconAreaWidth;

        /// <summary>
        /// 自動計算したアイコン全体の大きさに適用する倍率です。
        /// </summary>
        [Min(0.01f)]
        [Tooltip("アイコンと枠背景のサイズ倍率です。1で標準、0.8で80%、1.2で120%になります。中央揃えと指定した余白を維持します。")]
        [SerializeField]
        private float _iconScale = 1.0f;

        /// <summary>
        /// キャラアイコンから独立して設定するロールボタンの一辺のサイズです。
        /// </summary>
        [Min(1.0f)]
        [Tooltip("ロールボタンの一辺をCanvasのUI単位で指定します。ロール画像も連動して拡縮します。横幅を超える場合は自動縮小します。再生中の変更も反映します。")]
        [SerializeField]
        private float _roleButtonSize = 156.0f;

        /// <summary>
        /// キャラ列と幅を揃える際に、隣り合うロールタイル間へ確保する最小の余白です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _roleIconSpacing = 32.0f;

        /// <summary>
        /// スクロールバーの高さです。
        /// </summary>
        [Min(1.0f)]
        [SerializeField]
        private float _scrollbarHeight = 16.0f;

        /// <summary>
        /// 自動配置されたスクロールバーのY位置へ加算する移動量です。
        /// </summary>
        [Tooltip("0で標準位置、正数で上、負数で下へ移動します。キャラ一覧の位置や高さは変わりません。")]
        [SerializeField]
        private float _scrollbarYOffset;

        /// <summary>
        /// 配置エリアから求める自動間隔の代わりに、指定した余白を使用します。
        /// </summary>
        [SerializeField]
        private bool _useCustomIconSpacing;

        /// <summary>
        /// 隣り合うアイコン背景の端と端の間に設ける余白です。
        /// </summary>
        [Tooltip("Use Custom Icon Spacingが有効な場合のアイコン間の余白です。0で背景同士が接し、マイナス値で重なります。アイコンの大きさは変わりません。")]
        [SerializeField]
        private float _iconSpacing = 16.0f;

        /// <summary>
        /// 未選択のロールタイルの背景色です。
        /// </summary>
        [Header("Role Tile Colors")]
        [SerializeField]
        private Color _unselectedRoleBackgroundColor = new(1, 1, 1, 0.11764706f);

        /// <summary>
        /// 選択中のロールタイルの背景色です。
        /// </summary>
        [SerializeField]
        private Color _selectedRoleBackgroundColor = new(1, 1, 1, 0.11764706f);

        /// <summary>
        /// 未選択のロールタイルの枠線色です。
        /// </summary>
        [SerializeField]
        private Color _unselectedRoleBorderColor = new(1, 1, 1, 0.39215687f);

        /// <summary>
        /// 選択中のロールタイルの枠線色です。
        /// </summary>
        [SerializeField]
        private Color _selectedRoleBorderColor = new(0.25f, 1, 1, 1);

        /// <summary>
        /// ロールタイルの枠線の太さです。0で非表示になります。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _roleBorderThickness = 1.0f;

        /// <summary>
        /// 未選択のキャラ背景グラデーションの始点色です。
        /// </summary>
        [Header("Character Tile Colors")]
        [InspectorName("Unselected Character Background Start Color")]
        [SerializeField]
        private Color _unselectedCharacterBackgroundColor = new(1, 1, 1, 0.11764706f);

        /// <summary>
        /// 選択中のキャラ背景グラデーションの始点色です。
        /// </summary>
        [InspectorName("Selected Character Background Start Color")]
        [SerializeField]
        private Color _selectedCharacterBackgroundColor = new(1, 1, 1, 0.11764706f);

        /// <summary>
        /// 未選択のキャラ背景グラデーションの終点色です。
        /// </summary>
        [SerializeField]
        private Color _unselectedCharacterBackgroundEndColor = new(0.025f, 0.05f, 0.075f, 0.6f);

        /// <summary>
        /// 選択中のキャラ背景グラデーションの終点色です。
        /// </summary>
        [SerializeField]
        private Color _selectedCharacterBackgroundEndColor = new(0.04f, 0.18f, 0.2f, 0.7f);

        /// <summary>
        /// キャラ背景グラデーションの方向です。
        /// </summary>
        [Range(0.0f, 360.0f)]
        [Tooltip("0度で左から右、90度で上から下です。Start Colorが始点色、End Colorが終点色です。")]
        [SerializeField]
        private float _characterBackgroundAngle = 90.0f;

        /// <summary>
        /// 未選択のキャラタイルの枠線色です。
        /// </summary>
        [SerializeField]
        private Color _unselectedCharacterBorderColor = new(1, 1, 1, 0.39215687f);

        /// <summary>
        /// 選択中のキャラタイルの枠線色です。
        /// </summary>
        [SerializeField]
        private Color _selectedCharacterBorderColor = new(0.25f, 1, 1, 1);

        /// <summary>
        /// キャラタイルの枠線の太さです。0で非表示になります。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _characterBorderThickness = 1.0f;

        /// <summary>
        /// ロールのシルエットを表示する色です。
        /// </summary>
        [SerializeField]
        private Color _roleIconColor = new(0.015f, 0.035f, 0.045f, 1.0f);

        /// <summary>
        /// Inspectorで変更したアイコンの配置を次のフレームへ反映します。
        /// </summary>
        private bool _isIconLayoutDirty;

        /// <summary>
        /// シーンの表示枠と実行時に複製した表示枠です。
        /// </summary>
        private readonly List<CharacterSelectIcon> _runtimeIcons = new();

        /// <summary>
        /// 各表示枠の背景グラデーションと枠線です。
        /// </summary>
        private readonly List<CharacterTileBindings> _characterTiles = new();

        /// <summary>
        /// 選択と閲覧位置を分離したキャラクター一覧です。
        /// </summary>
        private CharacterRosterCarousel _carousel;

        [SerializeField]
        private GameObject[] _panels = Array.Empty<GameObject>();

        [SerializeField]
        private Image[] _tabs = Array.Empty<Image>();

        /// <summary>
        /// 兵装一覧の各スロットへ表示する消費行動力です。
        /// </summary>
        [SerializeField]
        private TMP_Text[] _weaponActionCosts = Array.Empty<TMP_Text>();

        [SerializeField]
        private TMP_Text[] _equipmentCounts = Array.Empty<TMP_Text>();

        /// <summary>
        /// 兵装をマウスオーバーしている間だけ左側に表示する詳細パネルです。
        /// </summary>
        [SerializeField]
        private GameObject _weaponDetails;

        [SerializeField]
        private Image _weaponIcon;

        [SerializeField]
        private TMP_Text _weaponName;

        [SerializeField]
        private TMP_Text _weaponSummary;

        [SerializeField]
        private TMP_Text _weaponDescription;

        [SerializeField]
        private TMP_Text _weaponCost;

        [SerializeField]
        private TMP_Text _characterDescription;

        [SerializeField]
        private SoloCharacterStatView[] _stats = Array.Empty<SoloCharacterStatView>();

        private readonly SoloCharacterSelectionPresenter _presenter = new();
        private Coroutine _initializeCoroutine;
        private int _hoveredWeaponSlot = -1;

        public bool CanInteract => !UiSceneNavigation.IsChanging && _selection != null && _selection.CanSelectCharacter && !_presenter.IsClosing &&
            (SettingsUIManager.Instance == null || !SettingsUIManager.Instance.IsOpen);

        /// <summary>
        /// 選択通知を購読し、データの読み込み後に一覧を初期化します。
        /// </summary>
        private void OnEnable()
        {
            if (_selection == null)
            {
                Debug.LogError("ソロ選択画面の管理コンポーネントが設定されていません。", this);
                return;
            }

            _presenter.Resume();
            _selection.CharacterChanged += OnCharacterChanged;
            SetTab(0);
            _initializeCoroutine = StartCoroutine(InitializeRoster());
        }

        /// <summary>
        /// 画面を離れるときに購読と初期化待機を停止します。
        /// </summary>
        private void OnDisable()
        {
            HideWeaponDetails();
            if (_selection != null)
            {
                _selection.CharacterChanged -= OnCharacterChanged;
            }

            if (_initializeCoroutine != null)
            {
                StopCoroutine(_initializeCoroutine);
                _initializeCoroutine = null;
            }
        }

        /// <summary>
        /// データ取得完了後、既存アイコンと同じ順序で一覧と初期選択を設定します。
        /// </summary>
        private IEnumerator InitializeRoster()
        {
            while (GameDataRepository.Instance == null || !GameDataRepository.Instance.IsLoaded)
            {
                if (GameDataRepository.Instance != null && GameDataRepository.Instance.InitializationError != null)
                {
                    _initializeCoroutine = null;
                    yield break;
                }

                yield return null;
            }

            _presenter.Initialize(GameDataRepository.Instance);

            yield return null;
            _initializeCoroutine = null;
            ConfigureIcons();
            _carousel?.ReloadCharacters();
            if (_selection.SelectedCharacterData != null && _presenter.IndexOf(_selection.SelectedCharacterData) >= 0)
            {
                _carousel?.RevealCharacter(_presenter.IndexOf(_selection.SelectedCharacterData));
                OnCharacterChanged(_selection.SelectedCharacterData);
            }
            else
            {
                _selection.ClearSelection();
                BindIconPage(0);
                if (_presenter.Characters.Count > 0 && _runtimeIcons.Count > 0)
                {
                    SelectCarouselCharacter(0);
                }
            }
        }

        /// <summary>
        /// Inspectorの表示枠数に合わせてアイコンと背景を複製し、横一列へ配置します。
        /// </summary>
        private void ConfigureIcons()
        {
            if (_carousel != null)
            {
                _isIconLayoutDirty = false;
                return;
            }
            if (_runtimeIcons.Count == 0)
            {
                foreach (CharacterSelectIcon icon in _icons)
                {
                    if (icon != null)
                    {
                        _runtimeIcons.Add(icon);
                    }
                }
            }

            if (_runtimeIcons.Count == 0)
            {
                Debug.LogError("ソロ選択画面の表示枠テンプレートが設定されていません。", this);
                return;
            }

            Transform template = _runtimeIcons[0].transform.parent;
            RectTransform container = template.parent as RectTransform;
            if (container == null)
            {
                Debug.LogError("ソロ選択画面の表示枠の親にRectTransformが必要です。", this);
                return;
            }

            int slotCount = Mathf.Max(1, _slotsPerPage);
            while (_runtimeIcons.Count < slotCount + 2)
            {
                Transform clone = Instantiate(template, container);
                CharacterSelectIcon icon = clone.GetComponentInChildren<CharacterSelectIcon>(true);
                _runtimeIcons.Add(icon);
                foreach (Transform child in clone.GetComponentsInChildren<Transform>(true))
                {
                    if (child.CompareTag("UI"))
                    {
                        UIManager.Instance.RegisterUIGroup(child.gameObject, "Characters");
                    }
                }
            }

            for (int slot = 0; slot < _runtimeIcons.Count; slot++)
            {
                _runtimeIcons[slot].transform.parent.gameObject.SetActive(slot < slotCount);
            }

            LayoutIcons();
            var roots = new List<RectTransform>();
            foreach (CharacterSelectIcon icon in _runtimeIcons)
            {
                RectTransform root = CreateCarouselRoot(icon.transform.parent);
                _characterTiles.Add(CreateCharacterTile(root, icon));
                roots.Add(root);
            }

            foreach (SoloCharacterSelectionClick click in GetComponentsInChildren<SoloCharacterSelectionClick>(true))
            {
                if (click.IsListNavigation)
                {
                    click.gameObject.SetActive(false);
                }
            }

            _carousel = container.gameObject.AddComponent<CharacterRosterCarousel>();
            float areaWidth = _iconAreaWidth > 0.0f ? _iconAreaWidth : container.rect.width;
            _carousel.Initialize(roots, _presenter.Characters, slotCount, areaWidth, container.rect.height,
                areaWidth, container.rect.center, _role.font,
                _presenter.GetRoleIcon,
                () => _roleButtonSize,
                BindCarouselIcon, SelectCarouselCharacter, () => CanInteract);
            ApplySelectionAppearance();
        }

        /// <summary>
        /// 通常のTransformで作られた表示枠を、キャラクター一覧用の矩形で包みます。
        /// </summary>
        /// <remarks>
        /// アイコンと背景の既存階層や参照を維持し、表示位置とスケールを外側の矩形へ移します。
        /// </remarks>
        private static RectTransform CreateCarouselRoot(Transform root)
        {
            if (root is RectTransform rect)
            {
                return rect;
            }

            bool wasActive = root.gameObject.activeSelf;
            root.gameObject.SetActive(true);
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root);
            var wrapper = new GameObject(root.name + " Carousel Root", typeof(RectTransform));
            wrapper.layer = root.gameObject.layer;
            RectTransform wrapperRect = wrapper.GetComponent<RectTransform>();
            wrapperRect.SetParent(root.parent, false);
            wrapperRect.SetSiblingIndex(root.GetSiblingIndex());
            wrapperRect.localPosition = root.localPosition;
            wrapperRect.localRotation = root.localRotation;
            wrapperRect.localScale = root.localScale;
            wrapperRect.sizeDelta = new Vector2(
                Mathf.Max(1.0f, bounds.size.x + Mathf.Abs(bounds.center.x) * 2.0f),
                Mathf.Max(1.0f, bounds.size.y + Mathf.Abs(bounds.center.y) * 2.0f));
            wrapper.SetActive(wasActive);
            root.SetParent(wrapperRect, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one;
            root.gameObject.SetActive(true);
            return wrapperRect;
        }

        /// <summary>
        /// 既存のクリック処理を保ち、キャラ画像、背景と枠線を独立したタイルに整えます。
        /// </summary>
        private static CharacterTileBindings CreateCharacterTile(RectTransform root, CharacterSelectIcon icon)
        {
            Image portrait = icon.GetComponent<Image>();
            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic != portrait)
                {
                    graphic.enabled = false;
                }
            }

            foreach (MouseOverAlphaChanger hover in root.GetComponentsInChildren<MouseOverAlphaChanger>(true))
            {
                hover.enabled = false;
            }

            Image background = root.GetComponent<Image>();
            if (background == null)
            {
                background = root.gameObject.AddComponent<Image>();
            }

            background.enabled = true;
            background.sprite = null;
            background.raycastTarget = false;
            RectTransform portraitRect = (RectTransform)icon.transform;
            portraitRect.SetParent(root, false);
            portraitRect.anchorMin = Vector2.zero;
            portraitRect.anchorMax = Vector2.one;
            portraitRect.pivot = new Vector2(0.5f, 0.5f);
            portraitRect.offsetMin = Vector2.zero;
            portraitRect.offsetMax = Vector2.zero;
            portraitRect.localScale = Vector3.one;
            portrait.color = Color.white;
            portrait.preserveAspect = true;
            TileBackgroundGradient gradient = root.GetComponent<TileBackgroundGradient>();
            if (gradient == null)
            {
                gradient = root.gameObject.AddComponent<TileBackgroundGradient>();
            }

            TileBorderGraphic border = TileBorderGraphic.Create(root);
            border.transform.SetAsLastSibling();
            return new CharacterTileBindings { Root = root, Portrait = portrait, Gradient = gradient, Border = border };
        }

        /// <summary>
        /// ロールとキャラタイルへInspectorの表示設定を反映します。
        /// </summary>
        private void ApplySelectionAppearance()
        {
            if (_carousel == null)
            {
                return;
            }

            _carousel.SetScrollbarHeight(_scrollbarHeight);
            _carousel.SetScrollbarYOffset(_scrollbarYOffset);
            _carousel.SetRoleTileStyle(_unselectedRoleBackgroundColor, _selectedRoleBackgroundColor, _roleIconColor,
                _unselectedRoleBorderColor, _selectedRoleBorderColor, _roleBorderThickness, _characterBorderThickness, _roleIconSpacing);
            _carousel.SetIconSpacing(_useCustomIconSpacing, _iconSpacing);
            _carousel.RefreshSelection();
        }

        /// <summary>
        /// キャラタイルの選択状態に応じたグラデーションと枠線を設定します。
        /// </summary>
        private void SetCharacterTileSelected(int slot, bool isSelected)
        {
            CharacterTileBindings tile = _characterTiles[slot];
            tile.Gradient.SetGradient(
                isSelected ? _selectedCharacterBackgroundColor : _unselectedCharacterBackgroundColor,
                isSelected ? _selectedCharacterBackgroundEndColor : _unselectedCharacterBackgroundEndColor,
                _characterBackgroundAngle);
            float thickness = Mathf.Max(0.0f, _characterBorderThickness);
            tile.Border.enabled = thickness > 0.0f;
            tile.Border.color = isSelected ? _selectedCharacterBorderColor : _unselectedCharacterBorderColor;
            Vector3 scale = tile.Root.localScale;
            tile.Border.Thickness = new Vector2(thickness / Mathf.Max(0.01f, scale.x),
                thickness / Mathf.Max(0.01f, scale.y));
        }

        /// <summary>
        /// 指定された横幅の中央へアイコンを等間隔に並べます。
        /// </summary>
        private void LayoutIcons()
        {
            if (_runtimeIcons.Count == 0)
            {
                return;
            }

            RectTransform container = _runtimeIcons[0].transform.parent.parent as RectTransform;
            if (container == null)
            {
                return;
            }

            int slotCount = Mathf.Max(1, _slotsPerPage);
            float areaWidth = _iconAreaWidth > 0.0f ? _iconAreaWidth : container.rect.width;
            float width = areaWidth / slotCount;
            float scale = Mathf.Min(1.0f, Mathf.Min(width / 214.0f, container.rect.height / 200.0f));
            scale *= Mathf.Max(0.01f, _iconScale);
            float step = _useCustomIconSpacing ? Mathf.Max(0.0f, 200.0f * scale + _iconSpacing) : width;
            Vector3 center = container.rect.center;
            int visibleCount = 0;
            foreach (CharacterSelectIcon icon in _runtimeIcons)
            {
                if (icon.transform.parent.gameObject.activeSelf)
                {
                    visibleCount++;
                }
            }

            float firstCenter = center.x - (visibleCount - 1) * step * 0.5f;
            for (int slot = 0; slot < _runtimeIcons.Count; slot++)
            {
                Transform root = _runtimeIcons[slot].transform.parent;
                root.localPosition = new Vector3(firstCenter + slot * step, center.y, center.z);
                root.localScale = Vector3.one * scale;
            }

            _isIconLayoutDirty = false;
        }

        /// <summary>
        /// 指定キャラクターを含むページへ表示枠を割り当てます。
        /// </summary>
        private void BindIconPage(int selectedIndex)
        {
            if (_carousel != null)
            {
                _carousel.RefreshSelection();
                return;
            }
            int slotCount = Mathf.Max(1, _slotsPerPage);
            int pageStart = CharacterRosterPage.GetStartIndex(selectedIndex, slotCount);
            for (int slot = 0; slot < _runtimeIcons.Count; slot++)
            {
                int index = pageStart + slot;
                CharacterSelectIcon icon = _runtimeIcons[slot];
                bool isVisible = slot < slotCount && index < _presenter.Characters.Count;
                icon.transform.parent.gameObject.SetActive(isVisible);
                icon.BindCharacter(isVisible ? _presenter.Characters[index] : null);
                if (isVisible && index == selectedIndex)
                {
                    icon.ForceSelect();
                }
            }

            LayoutIcons();
        }

        /// <summary>
        /// 再利用枠に実際のキャラクターと選択表示を割り当てます。
        /// </summary>
        private void BindCarouselIcon(int slot, int index)
        {
            CharacterSelectIcon icon = _runtimeIcons[slot];
            icon.BindCharacter(_presenter.Characters[index]);
            bool isSelected = _selection.SelectedCharacterData == _presenter.Characters[index];
            icon.SetSelected(isSelected);
            CharacterTileBindings tile = _characterTiles[slot];
            tile.Portrait.sprite = _presenter.Characters[index].ProfileSelectionSprite;
            if (tile.Portrait.sprite == null)
            {
                tile.Portrait.sprite = _presenter.Characters[index].GameplaySprite;
            }

            tile.Portrait.enabled = tile.Portrait.sprite != null;
            SetCharacterTileSelected(slot, isSelected);
            _carousel.SetIconSelected(slot, isSelected);
        }

        /// <summary>
        /// ドラッグではなく解放時のクリックだけで出撃キャラクターを変更します。
        /// </summary>
        private void SelectCarouselCharacter(int index)
        {
            CharacterSelectIcon icon = _runtimeIcons.Find(item =>
                item.gameObject.activeInHierarchy && item.CharacterData == _presenter.Characters[index]);
            _selection.TrySelectCharacter(icon, _presenter.Characters[index]);
            _carousel.RefreshSelection();
        }

        /// <summary>
        /// 選択されたキャラクターの紹介、プレビューと装備を更新します。
        /// </summary>
        private void OnCharacterChanged(UnitParams character)
        {
            BindIconPage(_presenter.IndexOf(character));
            _role.text = character != null ? character.Type.ToString().ToUpperInvariant() : "UNIT";
            _romanizedName.text = character != null ? character.RomanizedName : string.Empty;
            _introduction.text = character != null ? character.RoleDescription : "キャラクターを選択してください。";
            _characterDescription.text = character != null && !string.IsNullOrWhiteSpace(character.Story)
                ? character.Story
                : _introduction.text;
            _background.sprite = character != null ? character.SoloSelectionBackgroundSprite : null;
            _background.enabled = _background.sprite != null;
            _modelViewport.Show(_selection.SelectedCharacterModel);
            float[] values = character != null
                ? new[] { character.PranaCapacity, character.MoveSpeed, character.InitialProactiveness }
                : new float[3];
            for (int index = 0; index < _stats.Length && index < values.Length; index++)
            {
                _stats[index].SetValue(values[index]);
            }

            HideWeaponDetails();
            BindWeapons(character);
        }

        /// <summary>
        /// MainとSubの8スロットへ、消費行動力と装備数を反映します。
        /// </summary>
        private void BindWeapons(UnitParams character)
        {
            _presenter.ReadWeapons(character, GameDataRepository.Instance);
            for (int slot = 0; slot < _presenter.Weapons.Count; slot++)
            {
                PranamData weapon = _presenter.Weapons[slot];
                _weaponActionCosts[slot].text = weapon != null ? $"消費行動力  {weapon.ActionPointCost}" : string.Empty;
            }

            _equipmentCounts[0].text = $"{_presenter.MainCount} / 4";
            _equipmentCounts[1].text = $"{_presenter.SubCount} / 4";
        }

        /// <summary>
        /// 左側の詳細パネルへ表示する兵装の概要を取得します。
        /// </summary>
        private static string GetSummary(PranamData weapon)
        {
            return !string.IsNullOrWhiteSpace(weapon.ProfileSummary)
                ? weapon.ProfileSummary.Replace("\n", " ")
                : weapon.Description;
        }

        /// <summary>
        /// マウスオーバーしている有効な兵装の詳細を左側へ表示します。
        /// </summary>
        /// <param name="slot">
        /// Mainの0～3またはSubの4～7を表す装備スロットです。
        /// </param>
        public void ShowWeaponDetails(int slot)
        {
            if (!CanInteract || _presenter.Tab != 0 || slot < 0 || slot >= _presenter.Weapons.Count || _presenter.Weapons[slot] == null)
            {
                HideWeaponDetails();
                return;
            }

            if (_hoveredWeaponSlot == slot && _weaponDetails.activeSelf)
            {
                return;
            }

            PranamData weapon = _presenter.Weapons[slot];
            _hoveredWeaponSlot = slot;
            _weaponIcon.sprite = weapon.Icon;
            _weaponIcon.enabled = weapon.Icon != null;
            _weaponName.text = weapon.DisplayName;
            _weaponSummary.text = GetSummary(weapon);
            _weaponDescription.text = weapon.Description;
            _weaponCost.text = $"消費行動力  {weapon.ActionPointCost}\n消費プラーナ  {weapon.PranaCost}";
            _weaponDetails.SetActive(true);
        }

        /// <summary>
        /// 終了したスロットの詳細だけを閉じ、別の兵装への移動を妨げないようにします。
        /// </summary>
        public void HideWeaponDetails(int slot)
        {
            if (_hoveredWeaponSlot == slot)
            {
                HideWeaponDetails();
            }
        }

        /// <summary>
        /// 詳細表示を閉じてマウスオーバー中の兵装を解除します。
        /// </summary>
        private void HideWeaponDetails()
        {
            _hoveredWeaponSlot = -1;
            if (_weaponDetails != null)
            {
                _weaponDetails.SetActive(false);
            }
        }

        /// <summary>
        /// 選択確定や設定画面の表示中は兵装の詳細を閉じます。
        /// </summary>
        private void LateUpdate()
        {
            ApplySelectionAppearance();
            if (_isIconLayoutDirty && _runtimeIcons.Count > 0)
            {
                ConfigureIcons();
                BindIconPage(_presenter.IndexOf(_selection.SelectedCharacterData));
            }

            if (_hoveredWeaponSlot >= 0 && !CanInteract)
            {
                HideWeaponDetails();
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// 再生中に変更した配置設定を次の表示更新へ通知します。
        /// </summary>
        private void OnValidate()
        {
            _isIconLayoutDirty = true;
        }
#endif

        /// <summary>
        /// タブとキャラクター一覧の操作を実行します。
        /// </summary>
        /// <param name="action">
        /// 0はタブ、2と3は一覧送り、4は戻る操作です。
        /// </param>
        /// <param name="index">
        /// 兵装一覧は0、ステータスは1です。
        /// </param>
        public void Execute(int action, int index)
        {
            if (!CanInteract)
            {
                return;
            }

            switch (action)
            {
                case 0:
                    SetTab(index);
                    break;
                case 2:
                    SelectRelative(-1);
                    break;
                case 3:
                    SelectRelative(1);
                    break;
                case 4:
                    ReturnToStageSelection();
                    break;
            }
        }

        /// <summary>
        /// 有効なタブだけを表示し、選択中の見出しをシアンで強調します。
        /// </summary>
        private void SetTab(int index)
        {
            if (index < 0 || index >= _panels.Length)
            {
                return;
            }

            HideWeaponDetails();
            _presenter.SelectTab(index, _panels.Length);
            for (int tab = 0; tab < _panels.Length; tab++)
            {
                _panels[tab].SetActive(tab == _presenter.Tab);
                _tabs[tab].color = tab == _presenter.Tab
                    ? new Color(0.055f, 0.27f, 0.36f, 0.96f)
                    : new Color(0.025f, 0.075f, 0.1f, 0.94f);
            }
        }

        /// <summary>
        /// 絞り込まれた一覧内で前後のキャラクターを選択し、先頭と末尾で停止します。
        /// </summary>
        private void SelectRelative(int direction)
        {
            if (_carousel == null || _runtimeIcons.Count == 0)
            {
                return;
            }

            int current = _presenter.IndexOf(_selection.SelectedCharacterData);
            if (_carousel.TryGetRelativeIndex(current, direction, out int next))
            {
                _carousel.RevealCharacter(next);
                SelectCarouselCharacter(next);
            }
        }

        /// <summary>
        /// 準備状態を解除し、既存のゲームフロー経由でステージ選択へ戻ります。
        /// </summary>
        private void ReturnToStageSelection()
        {
            _presenter.BeginClose();
            SoloCharacterNavigationService.ReturnToStages(_selection);
        }

        /// <summary>
        /// キャラタイルを構成する表示コンポーネントを保持します。
        /// </summary>
        private sealed class CharacterTileBindings
        {
            /// <summary>
            /// 一覧が配置と拡縮を制御する矩形です。
            /// </summary>
            public RectTransform Root;

            /// <summary>
            /// 背景から独立したキャラ画像です。
            /// </summary>
            public Image Portrait;

            /// <summary>
            /// タイル背景のグラデーションです。
            /// </summary>
            public TileBackgroundGradient Gradient;

            /// <summary>
            /// タイルの外周だけを描画する枠線です。
            /// </summary>
            public TileBorderGraphic Border;
        }

    }
}
