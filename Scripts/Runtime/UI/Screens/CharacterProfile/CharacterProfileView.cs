using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

using PranaTactics.Core;
using PranaTactics.UI.Interaction;
using PranaTactics.Pranam;
using PranaTactics.UI.Screens.PranamProfile;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens.CharacterProfile
{
    /// <summary>
    /// シーンに配置されたUIへキャラクターデータを表示し、閲覧対象を切り替えます。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterProfileView : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField]
        private IconData _roleIcons;

        [SerializeField]
        private PranamData[] _pranamData = Array.Empty<PranamData>();

        [Header("Profile")]
        [SerializeField]
        private TMP_Text _name;

        [SerializeField]
        private TMP_Text _romanizedName;

        [SerializeField]
        private TMP_Text _number;

        [SerializeField]
        private TMP_Text _largeNumber;

        [SerializeField]
        private TMP_Text _role;

        [SerializeField]
        private TMP_Text _roleDescription;

        [SerializeField]
        private TMP_Text _story;

        [SerializeField]
        private Image _portrait;

        [SerializeField]
        private Image _background;

        [SerializeField]
        private AspectRatioFitter _backgroundAspect;

        [SerializeField]
        private AspectRatioFitter _portraitAspect;

        [SerializeField]
        private Image _roleIcon;

        [Header("Statistics")]
        [SerializeField]
        private CharacterStatView[] _stats = Array.Empty<CharacterStatView>();

        [Header("Pranam")]
        [SerializeField]
        private Image[] _pranamIcons = Array.Empty<Image>();

        [SerializeField]
        private TMP_Text[] _pranamNames = Array.Empty<TMP_Text>();

        [Header("Selection")]
        [SerializeField]
        private CharacterThumbnailView[] _thumbnails = Array.Empty<CharacterThumbnailView>();

        /// <summary>
        /// 一覧に同時表示するキャラクターアイコンの数です。
        /// </summary>
        [Min(1)]
        [Tooltip("同時表示するアイコン数を設定します。")]
        [SerializeField]
        private int _slotsPerPage = 9;

        /// <summary>
        /// 隣接するアイコン枠の間に確保するキャンバス上の余白です。
        /// </summary>
        [Min(0.0f)]
        [Tooltip("アイコン間の余白です。小さくするとアイコンが大きくなります。縦幅を超える場合は自動縮小します。")]
        [SerializeField]
        private float _iconSpacing = 12.0f;

        /// <summary>
        /// キャラアイコンから独立して設定するロールボタンの一辺のサイズです。
        /// </summary>
        [Min(1.0f)]
        [Tooltip("ロールボタンの一辺をCanvasのUI単位で指定します。ロール画像も連動して拡縮します。横幅を超える場合は自動縮小します。再生中の変更も反映します。")]
        [SerializeField]
        private float _roleButtonSize = 141.0f;

        /// <summary>
        /// キャラ列と幅を揃える際に、隣り合うロールタイル間へ確保する最小の余白です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _roleIconSpacing = 32.0f;

        /// <summary>
        /// 一覧の横位置を決定するキャラクター表示領域です。
        /// </summary>
        [SerializeField]
        private RectTransform _portraitViewport;

        /// <summary>
        /// キャラクター表示領域の左側から除く帯の領域です。
        /// </summary>
        [SerializeField]
        private RectTransform _leftRail;

        /// <summary>
        /// スクロールバーの高さです。
        /// </summary>
        [Min(1.0f)]
        [Tooltip("CanvasのUI単位で指定します。一覧の最小高さを保てない場合は自動で制限します。")]
        [SerializeField]
        private float _scrollbarHeight = 16.0f;

        /// <summary>
        /// 自動配置されたスクロールバーのY位置へ加算する移動量です。
        /// </summary>
        [Tooltip("0で標準位置、正数で上、負数で下へ移動します。キャラ一覧の位置や高さは変わりません。")]
        [SerializeField]
        private float _scrollbarYOffset;

        /// <summary>
        /// 実行時に表示枠を移動する前に取得した一覧コンテナーです。
        /// </summary>
        private RectTransform _thumbnailContainer;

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
        /// 選択と閲覧位置を分離したキャラクター一覧です。
        /// </summary>
        private CharacterRosterCarousel _carousel;

        [SerializeField]
        private TMP_Text _selectionCount;

        private readonly CharacterProfilePresenter _presenter = new();

        /// <summary>
        /// シーンの表示枠と実行時に複製した表示枠です。
        /// </summary>
        private readonly List<CharacterThumbnailView> _runtimeThumbnails = new();

        /// <summary>
        /// データ読み込みを待機している初期化処理です。
        /// </summary>
        private Coroutine _initializeCoroutine;

        /// <summary>
        /// 背面の入力を停止し、終了時に元の状態へ戻します。
        /// </summary>
        private readonly UiScreenSuspension _suspension = new(UiSuspensionMode.InputOnly);

        private bool _isClosing;

        public bool CanInteract => !UiSceneNavigation.IsChanging && isActiveAndEnabled &&
            !SceneManager.GetSceneByName("GamePlayModeUI").isLoaded &&
            (SettingsUIManager.Instance == null || !SettingsUIManager.Instance.IsOpen) && !_isClosing && !PranamProfileNavigation.IsOpenOrLoading;

        /// <summary>
        /// 閲覧対象と装備画像を検証し、直接シーンを再生する場合の入力を用意します。
        /// </summary>
        private void Awake()
        {
            UiInputServices.EnsureInitialized();

            if (GameDataRepository.Instance == null)
            {
                new GameObject("Profile Data Repository", typeof(GameDataRepository));
            }

            _presenter.RegisterPranams(_pranamData);
            PranamProfileRegistry registry = Resources.Load<PranamProfileRegistry>(PranamProfileRegistry.ResourcePath);
            if (registry != null)
            {
                _presenter.RegisterPranams(registry.Weapons);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// シーン内のUIへ初期表示を反映します。
        /// </summary>
        private void OnEnable()
        {
            _suspension.Suspend(gameObject.scene, "LobbyScene");
            ShowSelectedCharacter();
            _initializeCoroutine = StartCoroutine(InitializeRoster());
        }

        /// <summary>
        /// 画面を閉じたときに初期化待機を停止します。
        /// </summary>
        private void OnDisable()
        {
            _suspension.Resume();
            if (_initializeCoroutine != null)
            {
                StopCoroutine(_initializeCoroutine);
                _initializeCoroutine = null;
            }
        }

        /// <summary>
        /// データ読み込み後に使用可能な全キャラクターと表示枠を更新します。
        /// </summary>
        private IEnumerator InitializeRoster()
        {
            GameDataRepository repository = GameDataRepository.Instance;
            while (repository != null && !repository.IsLoaded && repository.InitializationError == null)
            {
                yield return null;
            }

            _initializeCoroutine = null;
            _presenter.SetCharacters(repository != null && repository.IsLoaded
                ? repository.GetPlayerCharactersData() : null);
            ConfigureThumbnails();
            _carousel?.ReloadCharacters();
            _carousel?.RevealCharacter(_presenter.SelectedIndex);
            ShowSelectedCharacter();
        }

        /// <summary>
        /// Inspectorの表示枠数に合わせてシーンの先頭枠を複製します。
        /// </summary>
        private void ConfigureThumbnails()
        {
            if (_carousel != null)
            {
                _carousel.RefreshSelection();
                return;
            }

            if (_runtimeThumbnails.Count == 0)
            {
                foreach (CharacterThumbnailView thumbnail in _thumbnails)
                {
                    if (thumbnail != null && thumbnail.Click != null && thumbnail.Image != null && thumbnail.Selection != null)
                    {
                        _runtimeThumbnails.Add(thumbnail);
                    }
                }
            }

            if (_runtimeThumbnails.Count == 0)
            {
                Debug.LogError("プロフィールの表示枠テンプレートが設定されていません。", this);
                return;
            }

            CharacterThumbnailView template = _runtimeThumbnails[0];
            int slotCount = Mathf.Max(1, _slotsPerPage);
            while (_runtimeThumbnails.Count < slotCount + 2)
            {
                CharacterProfileClick click = Instantiate(template.Click, template.Click.transform.parent);
                CharacterThumbnailView thumbnail = click.GetComponent<CharacterThumbnailView>();
                _runtimeThumbnails.Add(thumbnail);
                UIManager.Instance.RegisterUIGroup(click.gameObject, "CharacterProfile");
            }

            HorizontalLayoutGroup layout = template.Click.transform.parent.GetComponent<HorizontalLayoutGroup>();
            foreach (CharacterThumbnailView thumbnail in _runtimeThumbnails)
            {
                thumbnail.Background = thumbnail.Click.GetComponent<Image>();
                thumbnail.BackgroundGradient = thumbnail.Click.GetComponent<TileBackgroundGradient>();
                if (thumbnail.BackgroundGradient == null)
                {
                    thumbnail.BackgroundGradient = thumbnail.Click.gameObject.AddComponent<TileBackgroundGradient>();
                }

                thumbnail.Border = TileBorderGraphic.Create(thumbnail.Click.transform);
            }

            RectTransform container = (RectTransform)template.Click.transform.parent;
            _thumbnailContainer = container;
            RefreshSelectionLayout();
            RectTransform templateRect = (RectTransform)template.Click.transform;
            RectTransform panel = container;
            float slotWidth = Mathf.Max(1.0f, panel.rect.width - 24.0f) / slotCount;
            float spacing = Mathf.Clamp(_iconSpacing, 0.0f, Mathf.Max(0.0f, slotWidth - 1.0f));
            float scale = Mathf.Max(1.0f, slotWidth - spacing) / Mathf.Max(1.0f, templateRect.rect.width);
            scale = Mathf.Min(scale, Mathf.Max(24.0f, panel.rect.height - 24.0f) / Mathf.Max(1.0f, templateRect.rect.height));
            float areaWidth = Mathf.Max(1.0f, panel.rect.width - 24.0f);
            for (int slot = 0; slot < _runtimeThumbnails.Count; slot++)
            {
                CharacterThumbnailView thumbnail = _runtimeThumbnails[slot];
                thumbnail.Click.ConfigureThumbnail(this, slot);
                thumbnail.Click.transform.localScale = Vector3.one * scale;
                thumbnail.Click.gameObject.SetActive(slot < slotCount);
            }

            if (layout != null)
            {
                layout.enabled = false;
            }

            var roots = new List<RectTransform>();
            foreach (CharacterThumbnailView thumbnail in _runtimeThumbnails)
            {
                roots.Add((RectTransform)thumbnail.Click.transform);
            }

            foreach (CharacterProfileClick click in GetComponentsInChildren<CharacterProfileClick>(true))
            {
                if (click.IsListNavigation)
                {
                    click.gameObject.SetActive(false);
                }
            }

            _carousel = container.gameObject.AddComponent<CharacterRosterCarousel>();
            Vector3 center = container.InverseTransformPoint(panel.TransformPoint(panel.rect.center));
            _carousel.Initialize(roots, _presenter.Characters, slotCount, areaWidth,
                panel.rect.height, Mathf.Max(1.0f, panel.rect.width - 24.0f), center, _role.font,
                role => _roleIcons != null ? _roleIcons.GetSprite(role.ToString()) : null,
                () => _roleButtonSize,
                BindCarouselThumbnail, SelectCharacter, () => CanInteract);
            ApplySelectionAppearance();
        }

        /// <summary>
        /// Inspectorの色と太さを、ロールとキャラの各タイルへ反映します。
        /// </summary>
        private void ApplySelectionAppearance()
        {
            RefreshSelectionLayout();
            if (_carousel == null)
            {
                return;
            }

            _carousel.SetScrollbarHeight(_scrollbarHeight);
            _carousel.SetScrollbarYOffset(_scrollbarYOffset);
            _carousel.SetRoleTileStyle(_unselectedRoleBackgroundColor, _selectedRoleBackgroundColor, _roleIconColor,
                _unselectedRoleBorderColor, _selectedRoleBorderColor, _roleBorderThickness, _characterBorderThickness, _roleIconSpacing);

            _carousel.RefreshSelection();
        }

        /// <summary>
        /// 左帯を除いたキャラクター表示領域の中央へ一覧の横位置を合わせます。
        /// </summary>
        /// <remarks>
        /// 編集プレビューからも呼び出し、表示領域のサイズ変更を反映します。
        /// </remarks>
        public void RefreshSelectionLayout()
        {
            if (_thumbnailContainer == null && _thumbnails.Length > 0 && _thumbnails[0].Click != null)
            {
                _thumbnailContainer = _thumbnails[0].Click.transform.parent as RectTransform;
            }

            if (_thumbnailContainer == null || _portraitViewport == null || _leftRail == null)
            {
                return;
            }

            Transform parent = _thumbnailContainer.parent;
            Vector3 left = parent.InverseTransformPoint(_portraitViewport.TransformPoint(new Vector3(_portraitViewport.rect.xMin, 0)));
            Vector3 right = parent.InverseTransformPoint(_portraitViewport.TransformPoint(new Vector3(_portraitViewport.rect.xMax, 0)));
            Vector3 railLeft = parent.InverseTransformPoint(_leftRail.TransformPoint(new Vector3(_leftRail.rect.xMin, 0)));
            Vector3 railRight = parent.InverseTransformPoint(_leftRail.TransformPoint(new Vector3(_leftRail.rect.xMax, 0)));
            float railWidth = Mathf.Clamp(Mathf.Abs(railRight.x - railLeft.x), 0, right.x - left.x);
            float targetCenter = (left.x + railWidth + right.x) * 0.5f;
            float currentCenter = parent.InverseTransformPoint(_thumbnailContainer.TransformPoint(_thumbnailContainer.rect.center)).x;
            float offset = targetCenter - currentCenter;
            if (Mathf.Abs(offset) > 0.001f)
            {
                _thumbnailContainer.anchoredPosition += Vector2.right * offset;
            }
        }

        /// <summary>
        /// キーボードによるキャラクター切り替えを処理します。
        /// </summary>
        private void Update()
        {
            ApplySelectionAppearance();
            if (!CanInteract)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                Previous();
            }
            else if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                Next();
            }
        }

        /// <summary>
        /// 絞り込まれた一覧内の前のキャラクターへ切り替えます。
        /// </summary>
        public void Previous()
        {
            SelectRelative(-1);
        }

        /// <summary>
        /// 絞り込まれた一覧内の次のキャラクターへ切り替えます。
        /// </summary>
        public void Next()
        {
            SelectRelative(1);
        }

        /// <summary>
        /// 一覧の範囲内で選択を変更し、選択したサムネイルを表示します。
        /// </summary>
        private void SelectRelative(int direction)
        {
            if (CanInteract && _carousel != null &&
                _carousel.TryGetRelativeIndex(_presenter.SelectedIndex, direction, out int index))
            {
                _carousel.RevealCharacter(index);
                SelectCharacter(index);
            }
        }

        /// <summary>
        /// 表示中のページにあるサムネイルを選択します。
        /// </summary>
        public void SelectThumbnail(int slot)
        {
            if (!CanInteract || _runtimeThumbnails.Count == 0 || slot < 0 || slot >= Mathf.Max(1, _slotsPerPage))
            {
                return;
            }

            int slotCount = Mathf.Max(1, _slotsPerPage);
            int pageStart = CharacterRosterPage.GetStartIndex(_presenter.SelectedIndex, slotCount);
            if (pageStart + slot < _presenter.Characters.Count)
            {
                SelectCharacter(pageStart + slot);
            }
        }

        /// <summary>
        /// 指定キャラクターを選択し、UIを更新します。
        /// </summary>
        private void SelectCharacter(int index)
        {
            if (!CanInteract || _presenter.Characters.Count == 0)
            {
                return;
            }

            _presenter.Select(index);
            ShowSelectedCharacter();
        }

        /// <summary>
        /// シーン内の表示へ選択したUnitParamsを反映します。
        /// </summary>
        private void ShowSelectedCharacter()
        {
            if (_presenter.Characters.Count == 0)
            {
                _name.text = "キャラクター未登録";
                _romanizedName.text = string.Empty;
                _role.text = string.Empty;
                _roleDescription.text = string.Empty;
                _story.text = "使用可能なキャラクターが登録されていません。";
                _number.text = "UNIT / --";
                _largeNumber.text = "--";
                _portrait.enabled = false;
                _background.enabled = false;
                _roleIcon.enabled = false;
                _selectionCount.text = "0 / 0";

                foreach (CharacterStatView stat in _stats)
                {
                    stat.SetValue(0.0f);
                }

                BindPranam(null);
                BindThumbnails();
                return;
            }

            UnitParams character = _presenter.Characters[_presenter.SelectedIndex];
            _name.text = character.UnitName;
            _romanizedName.text = character.RomanizedName;
            _number.text = $"UNIT / {_presenter.SelectedIndex + 1:00}";
            _largeNumber.text = $"{_presenter.SelectedIndex + 1:00}";
            _role.text = character.Type.ToString().ToUpperInvariant();
            _roleDescription.text = character.RoleDescription;
            _story.text = string.IsNullOrWhiteSpace(character.Story) ? "プロフィールは未登録です。" : character.Story;
            SetSprite(_portrait, character.ProfileCharacterSprite);
            SetSprite(_background, character.ProfileBackgroundSprite);

            if (_background.sprite != null)
            {
                _backgroundAspect.aspectRatio = _background.sprite.rect.width / _background.sprite.rect.height;
            }

            if (_portrait.sprite != null)
            {
                _portraitAspect.aspectRatio = _portrait.sprite.rect.width / _portrait.sprite.rect.height;
            }

            SetSprite(_roleIcon, _roleIcons != null ? _roleIcons.GetSprite(character.Type.ToString()) : null);
            float[] values = { character.PranaCapacity, character.MoveSpeed, character.InitialProactiveness };

            for (int index = 0; index < _stats.Length && index < values.Length; index++)
            {
                _stats[index].SetValue(values[index]);
            }

            _selectionCount.text = $"{_presenter.SelectedIndex + 1:00} / {_presenter.Characters.Count:00}";
            BindPranam(character);
            BindThumbnails();
        }

        /// <summary>
        /// MainとSubの装備を名前で検索し、画像と名称を更新します。
        /// </summary>
        private void BindPranam(UnitParams character)
        {
            for (int index = 0; index < _pranamIcons.Length; index++)
            {
                string name = "NONE";

                if (character != null)
                {
                    character.TryGetPranamName(index < 4, index % 4, out name);
                }

                bool hasPranam = !string.IsNullOrWhiteSpace(name) && name != "NONE";
                Sprite sprite = null;

                if (hasPranam && _presenter.TryGetPranam(index, out PranamData pranam))
                {
                    sprite = pranam.Icon;
                }

                SetSprite(_pranamIcons[index], sprite);

                if (index < _pranamNames.Length)
                {
                    _pranamNames[index].text = hasPranam ? name : "—";
                }
            }
        }

        /// <summary>
        /// 表示中キャラクターの装備スロットに対応する兵装データを取得します。
        /// </summary>
        /// <param name="slot">
        /// Mainの0～3、Subの4～7を表すスロット番号です。
        /// </param>
        /// <param name="pranam">
        /// 登録済みの兵装データです。
        /// </param>
        public bool TryGetPranam(int slot, out PranamData pranam)
        {
            return _presenter.TryGetPranam(slot, out pranam);
        }

        /// <summary>
        /// サムネイルをページ単位で表示し、選択中の枠を強調します。
        /// </summary>
        private void BindThumbnails()
        {
            if (_carousel != null)
            {
                _carousel.RefreshSelection();
                return;
            }
            if (_runtimeThumbnails.Count == 0)
            {
                return;
            }

            int slotCount = Mathf.Max(1, _slotsPerPage);
            int pageStart = CharacterRosterPage.GetStartIndex(_presenter.SelectedIndex, slotCount);

            for (int slot = 0; slot < _runtimeThumbnails.Count; slot++)
            {
                int index = pageStart + slot;
                CharacterThumbnailView thumbnail = _runtimeThumbnails[slot];
                bool isVisible = slot < slotCount && index < _presenter.Characters.Count;
                thumbnail.Click.gameObject.SetActive(isVisible);

                if (!isVisible)
                {
                    continue;
                }

                UnitParams character = _presenter.Characters[index];
                SetSprite(thumbnail.Image, character.ProfileSelectionSprite);
                SetThumbnailSelected(thumbnail, index == _presenter.SelectedIndex);
            }
        }

        /// <summary>
        /// 再利用するサムネイルへ実際のキャラクターを割り当てます。
        /// </summary>
        private void BindCarouselThumbnail(int slot, int index)
        {
            CharacterThumbnailView thumbnail = _runtimeThumbnails[slot];
            SetSprite(thumbnail.Image, _presenter.Characters[index].ProfileSelectionSprite);
            SetThumbnailSelected(thumbnail, index == _presenter.SelectedIndex);
            _carousel.SetIconSelected(slot, index == _presenter.SelectedIndex);
        }

        /// <summary>
        /// 選択状態に対応する背景色、枠線色と太さを適用します。
        /// </summary>
        private void SetThumbnailSelected(CharacterThumbnailView thumbnail, bool isSelected)
        {
            thumbnail.Selection.SetActive(false);
            if (thumbnail.Background != null)
            {
                Color startColor = isSelected ? _selectedCharacterBackgroundColor : _unselectedCharacterBackgroundColor;
                Color endColor = isSelected ? _selectedCharacterBackgroundEndColor : _unselectedCharacterBackgroundEndColor;
                thumbnail.BackgroundGradient.SetGradient(startColor, endColor, _characterBackgroundAngle);
            }

            if (thumbnail.Border != null)
            {
                float thickness = Mathf.Max(0, _characterBorderThickness);
                thumbnail.Border.enabled = thickness > 0;
                thumbnail.Border.color = isSelected ? _selectedCharacterBorderColor : _unselectedCharacterBorderColor;
                Vector3 scale = thumbnail.Click.transform.localScale;
                thumbnail.Border.Thickness = new Vector2(thickness / Mathf.Max(0.01f, scale.x),
                    thickness / Mathf.Max(0.01f, scale.y));
            }
        }

        /// <summary>
        /// 未設定の画像を白い矩形にせず非表示にします。
        /// </summary>
        private static void SetSprite(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
        }

        /// <summary>
        /// ロビーへ戻り、プロフィールのシーンだけを解放します。
        /// </summary>
        public void Close()
        {
            if (_isClosing)
            {
                return;
            }

            _isClosing = true;
            UiSceneNavigation.Return(gameObject.scene, "LobbyScene");
        }

    }
}
