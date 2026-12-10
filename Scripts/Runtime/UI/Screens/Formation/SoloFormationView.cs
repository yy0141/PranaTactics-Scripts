using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

using PranaTactics.Match.Solo.Formation;
using PranaTactics.UI.Interaction;
using PranaTactics.UI.Screens.GamePlayMode;
using PranaTactics.Unit;

using Tile = PranaTactics.UI.UiTileView;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// シーンに配置した5保存枠・4人編成・ロール一覧を表示し、ロビーとの表示を共有します。
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class SoloFormationView : MonoBehaviour
    {
        [SerializeField]
        private bool _isLobby;
        [SerializeField]
        private TMP_Text _title;
        [SerializeField]
        private TMP_Text _status;
        [SerializeField]
        private TMP_Text _presetUnitCount;
        [SerializeField]
        private Tile[] _presets = Array.Empty<Tile>();
        [SerializeField]
        private Tile[] _members = Array.Empty<Tile>();
        [SerializeField]
        private Tile[] _characters = Array.Empty<Tile>();
        [SerializeField]
        private Tile[] _roles = Array.Empty<Tile>();
        [SerializeField]
        private SoloFormationCardDrag _cardDrag;
        [SerializeField]
        private SoloFormationPortraitLayout _portraitLayout;
        [SerializeField]
        private GameObject _stageSelectReturn;
        [SerializeField]
        private Canvas _legacyLobbyCanvas;
        [SerializeField]
        private GraphicRaycaster _legacyLobbyRaycaster;
        [Header("Tile Appearance")]
        [SerializeField]
        private Color _backgroundColor = new(0.06f, 0.1f, 0.12f, 0.88f);
        [SerializeField]
        private Color _selectedBackgroundColor = new(0.08f, 0.25f, 0.28f, 0.95f);
        [SerializeField]
        private Color _borderColor = new(0.35f, 0.48f, 0.52f, 0.8f);
        [SerializeField]
        private Color _selectedBorderColor = new(0.2f, 0.95f, 0.97f, 1.0f);
        [Min(0.0f)]
        [SerializeField]
        private float _borderThickness = 1.5f;

        [Header("Preset Tab Appearance")]
        [SerializeField]
        private Color _presetTabBackgroundColor = new(0.02f, 0.04f, 0.05f, 0.06f);
        [SerializeField]
        private Color _selectedPresetTabBackgroundColor = new(0.06f, 0.25f, 0.28f, 0.28f);
        [SerializeField]
        private Color _presetTabAccentColor = new(0.2f, 0.95f, 0.97f);

        [Header("Portrait Card Appearance")]
        [SerializeField]
        private TMP_FontAsset _portraitFont;
        [SerializeField]
        private Material _portraitTextMaterial;
        [SerializeField]
        private Color _portraitFamilyNameColor = new(0.86f, 0.89f, 0.92f);
        [Min(1.0f)]
        [SerializeField]
        private float _portraitFamilyNameFontSize = 28.0f;
        [SerializeField]
        private Color _portraitNameColor = new(0.95f, 0.96f, 0.97f);
        [SerializeField]
        private Color _portraitRoleColor = new(0.8f, 0.83f, 0.86f);
        [Min(1.0f)]
        [SerializeField]
        private float _portraitNameFontSize = 55.0f;
        [Min(1.0f)]
        [SerializeField]
        private float _portraitRoleFontSize = 23.0f;
        [SerializeField]
        private Color _portraitRuleColor = new(0.88f, 0.9f, 0.92f, 0.65f);
        [Min(0.0f)]
        [SerializeField]
        private float _portraitRuleThickness = 5.0f;

        [Header("Unit Roster Layout")]
        [SerializeField]
        private RectTransform _rosterContainer;
        [SerializeField]
        private GameObject _previewRoles;
        [SerializeField]
        private GameObject _previewScrollbar;
        [Min(1)]
        [SerializeField]
        private int _slotsPerPage = 9;
        [Min(1)]
        [SerializeField]
        private int _rosterColumns = 1;
        [Min(0.0f)]
        [SerializeField]
        private float _iconSpacing = 18.0f;
        [Min(1.0f)]
        [SerializeField]
        private float _roleButtonSize = 76.0f;
        [Min(0.0f)]
        [SerializeField]
        private float _roleIconSpacing = 24.0f;
        [Min(1.0f)]
        [SerializeField]
        private float _scrollbarHeight = 12.0f;
        [SerializeField]
        private float _scrollbarYOffset;
        [Header("Role Tile Colors")]
        [SerializeField]
        private Color _unselectedRoleBackgroundColor = new(1, 1, 1, 0.19607843f);
        [SerializeField]
        private Color _selectedRoleBackgroundColor = new(1, 1, 1, 0.5882353f);
        [SerializeField]
        private Color _unselectedRoleBorderColor = new(1, 1, 1, 0.39215687f);
        [SerializeField]
        private Color _selectedRoleBorderColor = Color.white;
        [SerializeField]
        private Color _roleIconColor = new(0.015f, 0.035f, 0.045f);
        [Min(0.0f)]
        [SerializeField]
        private float _roleBorderThickness = 1.0f;
        [Header("Character Tile Colors")]
        [SerializeField]
        private Color _unselectedCharacterBackgroundColor = new(0.3018868f, 0.3018868f, 0.3018868f);
        [SerializeField]
        private Color _selectedCharacterBackgroundColor = new(1, 1, 1, 0.5882353f);
        [SerializeField]
        private Color _unselectedCharacterBackgroundEndColor = Color.black;
        [SerializeField]
        private Color _selectedCharacterBackgroundEndColor = new(0.74213827f, 0.74213827f, 0.74213827f, 0.19607843f);
        [SerializeField]
        private Color _unselectedCharacterBorderColor = new(1, 1, 1, 0.09803922f);
        [SerializeField]
        private Color _selectedCharacterBorderColor = new(0.9622642f, 0.7423182f, 0);
        [Min(0.0f)]
        [SerializeField]
        private float _characterBorderThickness = 1.0f;
        [Range(0.0f, 360.0f)]
        [SerializeField]
        private float _characterBackgroundAngle = 90.0f;

        private CharacterRosterCarousel _carousel;
        private float _nextPreviewRefresh;
        private readonly UiScreenSuspension _suspension = new();
        private SoloFormationPresenter _presenter;
        private UiSubscription _formationChanges;
        private bool _refreshPending;
        private Canvas _lobbyCanvas;

        /// <summary>
        /// ロビーのシーン遷移前に準備された動画プレイヤーです。
        /// </summary>
        private LobbyPortraitPlayback _lobbyPortraitPlayback;

        /// <summary>
        /// 表示中の各ロビーカードに割り当てられた動画です。
        /// </summary>
        private readonly VideoClip[] _lobbyPortraitClips = new VideoClip[SoloFormationBook.k_MemberCount];

        public bool CanReorderCards => !_isLobby && CanUseFormationScreen();

        /// <summary>
        /// 編集時もシーン参照へ現在の編成を表示し、実行時だけ既存入力へ登録します。
        /// </summary>
        private void OnEnable()
        {
            _presenter ??= new SoloFormationPresenter(_isLobby,
                Application.isPlaying ? SoloFormationNavigation.SelectedMember : 0);
            _formationChanges?.Dispose();
            _formationChanges = _presenter.CreateSubscription(Refresh);
            if (Application.isPlaying)
            {
                _lobbyCanvas = _isLobby ? GetComponent<Canvas>() : null;
                if (_isLobby)
                {
                    _lobbyPortraitPlayback = LobbyPortraitPlayback.Session;
                    if (_lobbyPortraitPlayback == null && !TryGetComponent(out _lobbyPortraitPlayback))
                    {
                        _lobbyPortraitPlayback = gameObject.AddComponent<LobbyPortraitPlayback>();
                    }
                }

                UiInputServices.EnsureInitialized();

                foreach (SoloFormationClick click in GetSceneClicks())
                {
                    UIManager.Instance.RegisterUIGroup(click.gameObject, gameObject.scene.name + " Formation");
                }

                if (!_isLobby)
                {
                    _presenter.Resume(SoloFormationNavigation.SelectedMember);
                    _suspension.Suspend(gameObject.scene);
                }
            }

            _formationChanges.Connect();
            Refresh();
        }

        /// <summary>
        /// プロフィール画面と同じ一覧操作を、シーン配置されたタイルへ接続します。
        /// </summary>
        private void Start()
        {
            if (!Application.isPlaying || _isLobby || _rosterContainer == null || _carousel != null || _rosterColumns > 1)
            {
                return;
            }

            var items = new List<RectTransform>();
            foreach (Tile tile in _characters)
            {
                items.Add(tile.Background.rectTransform);
            }

            _previewRoles.SetActive(false);
            _previewScrollbar.SetActive(false);
            _carousel = _rosterContainer.gameObject.AddComponent<CharacterRosterCarousel>();
            SoloFormationCatalog catalog = _presenter.Catalog;
            _carousel.Initialize(items, catalog.Characters, _slotsPerPage, _rosterContainer.rect.width,
                _rosterContainer.rect.height, _rosterContainer.rect.width, _rosterContainer.rect.center,
                _title.font, catalog.GetRoleIcon, () => _roleButtonSize, BindRosterTile,
                index => Execute(SoloFormationAction.Character, index), CanInteractWithRoster);
            ApplyRosterAppearance();
        }

        /// <summary>
        /// 設定と画面遷移で一覧の入力を遮断します。
        /// </summary>
        private bool CanInteractWithRoster()
        {
            return CanUseFormationScreen() && (_cardDrag == null || !_cardDrag.IsDragging);
        }

        /// <summary>
        /// 現在の画面とモーダル・遷移状態から編成操作の可否を確認します。
        /// </summary>
        private bool CanUseFormationScreen()
        {
            return !UiSceneNavigation.IsChanging && Application.isPlaying && isActiveAndEnabled && !SoloFormationNavigation.IsLoading &&
                SceneManager.GetActiveScene() == gameObject.scene &&
                (SettingsUIManager.Instance == null || !SettingsUIManager.Instance.IsOpen);
        }

        /// <summary>
        /// 購読と自身が停止した元画面の描画・入力だけを復元します。
        /// </summary>
        private void OnDisable()
        {
            _formationChanges?.Dispose();
            if (_lobbyPortraitPlayback != null)
            {
                _lobbyPortraitPlayback.SetVisible(false);
            }

            _suspension.Resume();
            if (Application.isPlaying && UIManager.Instance != null)
            {
                foreach (SoloFormationClick click in GetSceneClicks())
                {
                    UIManager.Instance.UnregisterUI(click.gameObject);
                }
            }
        }

        /// <summary>
        /// 機能別ルートへ分割された同一シーン内の編成入力を取得します。
        /// </summary>
        private IEnumerable<SoloFormationClick> GetSceneClicks()
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                foreach (SoloFormationClick click in root.GetComponentsInChildren<SoloFormationClick>(true))
                {
                    yield return click;
                }
            }
        }

        /// <summary>
        /// Inspectorの色変更を表示へ反映します。
        /// </summary>
        private void OnValidate()
        {
            _refreshPending = true;
        }

        /// <summary>
        /// Inspectorでの変更をメインスレッド上で反映します。
        /// </summary>
        private void Update()
        {
            if (Application.isPlaying && _lobbyCanvas != null)
            {
                bool isLobbyActive = SceneManager.GetActiveScene().name == "LobbyScene";
                _lobbyCanvas.enabled = PlayModeSelection.IsSoloPlay && isLobbyActive;
                if (_legacyLobbyCanvas != null)
                {
                    _legacyLobbyCanvas.enabled = !PlayModeSelection.IsSoloPlay && isLobbyActive;
                }

                if (_legacyLobbyRaycaster != null)
                {
                    _legacyLobbyRaycaster.enabled = !PlayModeSelection.IsSoloPlay && isLobbyActive;
                }

                UpdateLobbyPortraitVideos();
            }

            if (!Application.isPlaying && Time.realtimeSinceStartup >= _nextPreviewRefresh)
            {
                _nextPreviewRefresh = Time.realtimeSinceStartup + 0.5f;
                _refreshPending = true;
            }

            if (_refreshPending)
            {
                _refreshPending = false;
                Refresh();
            }
        }

        /// <summary>
        /// 選択済みタイルのクリックと初期表示直後のホバーも制限します。
        /// </summary>
        public bool CanExecute(SoloFormationAction action, int index)
        {
            if (UiSceneNavigation.IsChanging || !Application.isPlaying || !isActiveAndEnabled || SoloFormationNavigation.IsLoading ||
                (_cardDrag != null && _cardDrag.IsDragging) ||
                (SettingsUIManager.Instance != null && SettingsUIManager.Instance.IsOpen) ||
                (_isLobby && (!PlayModeSelection.IsSoloPlay || SceneManager.GetActiveScene().name != "LobbyScene")))
            {
                return false;
            }

            if (action == SoloFormationAction.Member && IsPointerOverPromotion(index))
            {
                return false;
            }

            if ((action == SoloFormationAction.Promote || action == SoloFormationAction.ReturnToStageSelect) &&
                !CanUseFormationScreen())
            {
                return false;
            }

            return _presenter != null && _presenter.CanExecute(action, index);
        }

        /// <summary>
        /// 保存枠、編集するメンバー、ロールとキャラの操作を適用します。
        /// </summary>
        public void Execute(SoloFormationAction action, int index)
        {
            if (!CanExecute(action, index))
            {
                return;
            }

            if (_isLobby && action == SoloFormationAction.Preset && _lobbyPortraitPlayback != null)
            {
                _lobbyPortraitPlayback.RequestPreset(index);
                return;
            }

            _presenter.Execute(action, index);
            if (action == SoloFormationAction.ReturnToStageSelect)
            {
                return;
            }

            if (action == SoloFormationAction.Role && _carousel != null)
            {
                _carousel.SetRoleFilter(index == 0 ? null : (UnitParams.CharacterType?)(index - 1));
            }

            Refresh();
        }

        /// <summary>
        /// 子のプレイヤー切り替え操作と、背面のカード選択が同時に実行されることを防ぎます。
        /// </summary>
        private bool IsPointerOverPromotion(int index)
        {
            if (index < 0 || index >= _members.Length || _members[index].PromoteControl == null)
            {
                return false;
            }

            RectTransform control = (RectTransform)_members[index].PromoteControl.transform;
            Canvas canvas = control.GetComponentInParent<Canvas>();
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.RectangleContainsScreenPoint(control, Input.mousePosition, camera);
        }

        /// <summary>
        /// カード間の明示的な交換を保存し、編集対象を同じキャラの移動先へ追従させます。
        /// </summary>
        public bool TrySwapMembers(int source, int target)
        {
            return CanReorderCards && _presenter.TrySwapMembers(source, target);
        }

        /// <summary>
        /// 保存された編成と選択中ロールをシーン配置されたタイルへ表示します。
        /// </summary>
        public void Refresh()
        {
            _presenter ??= new SoloFormationPresenter(_isLobby, 0);
            if (_stageSelectReturn != null)
            {
                _stageSelectReturn.SetActive(!_isLobby && Application.isPlaying && SoloFormationNavigation.CanReturnToStageSelect);
            }

            SoloFormationCatalog catalog = _presenter.Catalog;
            if (catalog == null || catalog.Characters.Count < 4)
            {
                return;
            }

            SoloFormationBook book = _presenter.Book;
            if (_title != null)
            {
                _title.text = "FORMATION";
            }

            if (_status != null)
            {
                _status.text = _isLobby ? "SOLO SQUAD / 4 MEMBERS" :
                    $"{(_presenter.SelectedMember == 0 ? "PLAYER" : $"AI {_presenter.SelectedMember}")} を編集中  /  自動保存";
            }

            if (_presetUnitCount != null)
            {
                _presetUnitCount.text = $"{book.Members.Count} / {SoloFormationBook.k_MemberCount} UNITS";
            }

            for (int index = 0; index < _presets.Length; index++)
            {
                StylePreset(_presets[index], index == book.SelectedPreset);
            }

            for (int index = 0; index < _members.Length && index < 4; index++)
            {
                UnitParams member = catalog.Find(book.Members[index]);
                Tile tile = _members[index];
                Bind(tile, member, true);
                if (_isLobby && Application.isPlaying)
                {
                    _lobbyPortraitClips[index] = member.FormationPortraitVideo;
                    if (tile.Portrait is LobbyPortraitImage portrait)
                    {
                        portrait.SetVideoTexture(_lobbyPortraitPlayback != null
                            ? _lobbyPortraitPlayback.GetTexture(_lobbyPortraitClips[index]) : null);
                    }
                }

                if (tile.Role != null)
                {
                    tile.Role.text = member.Type.ToString().ToUpperInvariant();
                }

                if (_isLobby && tile.GetComponentInChildren<LobbyPortraitFrame>() is LobbyPortraitFrame frame)
                {
                    frame.color = member.LobbyPortraitFrameColor;
                    frame.SetRoleIcon(catalog.GetRoleIcon(member.Type));
                }

                StylePortrait(tile, !_isLobby && index == _presenter.SelectedMember);
            }

            if (Application.isPlaying && _isLobby)
            {
                UpdateLobbyPortraitVideos();
            }

            if (!_isLobby && Application.isPlaying && _portraitLayout != null)
            {
                _portraitLayout.Select(_presenter.SelectedMember);
            }

            if (_carousel != null)
            {
                ApplyRosterAppearance();
                return;
            }

            int visible = 0;
            for (int index = 0; index < _characters.Length && index < catalog.Characters.Count; index++)
            {
                UnitParams character = catalog.Characters[index];
                bool show = _presenter.RoleFilter == 0 || (int)character.Type == _presenter.RoleFilter - 1;
                Tile tile = _characters[index];
                tile.Background.gameObject.SetActive(show && visible < _slotsPerPage);
                if (show)
                {
                    float tileWidth = tile.Background.rectTransform.rect.width;
                    int columns = _rosterColumns > 1 ? _rosterColumns : _slotsPerPage;
                    float rowWidth = columns * tileWidth + (columns - 1) * _iconSpacing;
                    float start = _rosterContainer != null ? (_rosterContainer.rect.width - rowWidth) * 0.5f : 0;
                    tile.Background.rectTransform.anchoredPosition = new Vector2(start +
                        (visible % columns) * (tileWidth + _iconSpacing),
                        -(visible / columns) * (tile.Background.rectTransform.rect.height + _iconSpacing) - 2);
                    visible++;
                }

                BindRosterTile(index, index);
            }

            if (_previewScrollbar != null)
            {
                _previewScrollbar.SetActive(visible > _slotsPerPage);
            }

            RefreshPreviewLayout();
            for (int index = 0; index < _roles.Length; index++)
            {
                Tile role = _roles[index];
                if (index > 0 && role.Portrait != null)
                {
                    role.Portrait.sprite = catalog.GetRoleIcon((UnitParams.CharacterType)(index - 1));
                    role.Portrait.color = _roleIconColor;
                }

                StyleRoster(role, index == _presenter.RoleFilter, false, true);
            }
        }

        /// <summary>
        /// 非実行時もロールの大きさ・間隔とスクロールバーの高さ・位置を表示します。
        /// </summary>
        private void RefreshPreviewLayout()
        {
            if (_rosterContainer == null || _characters.Length == 0 || _previewRoles == null)
            {
                return;
            }

            int columns = _rosterColumns > 1 ? _rosterColumns : _slotsPerPage;
            float width = columns * _characters[0].Background.rectTransform.rect.width +
                (columns - 1) * _iconSpacing;
            float start = (_rosterContainer.rect.width - width) * 0.5f;
            float roleSize = Mathf.Min(_roleButtonSize, Mathf.Max(1, (width - 6 * _roleIconSpacing) / 7));
            RectTransform roles = (RectTransform)_previewRoles.transform;
            roles.anchoredPosition = _rosterContainer.anchoredPosition + new Vector2(start, roleSize + 8);
            roles.sizeDelta = new Vector2(width, roleSize);
            for (int index = 0; index < _roles.Length; index++)
            {
                Tile role = _roles[index];
                role.Background.rectTransform.sizeDelta = Vector2.one * roleSize;
                role.Background.rectTransform.anchoredPosition = new Vector2(index * (width - roleSize) / 6, 0);
                role.Border.rectTransform.sizeDelta = Vector2.one * roleSize;
                Graphic icon = index == 0 ? role.Background.GetComponentInChildren<NineDotIconGraphic>() : role.Portrait;
                float iconSize = index == 0 ? 65 : roleSize * 0.9f;
                icon.rectTransform.sizeDelta = Vector2.one * iconSize;
                icon.rectTransform.anchoredPosition = new Vector2((roleSize - iconSize) * 0.5f, -(roleSize - iconSize) * 0.5f);
            }

            if (_previewScrollbar != null)
            {
                RectTransform track = (RectTransform)_previewScrollbar.transform;
                track.anchoredPosition = _rosterContainer.anchoredPosition +
                    new Vector2(start, -_rosterContainer.rect.height + _scrollbarHeight + 6 + _scrollbarYOffset);
                track.sizeDelta = new Vector2(width, _scrollbarHeight);
                ((RectTransform)track.GetChild(0)).sizeDelta = new Vector2(width * Mathf.Min(1, _slotsPerPage / (float)_characters.Length), _scrollbarHeight);
            }
        }

        /// <summary>
        /// 表示枠へ顔画像と登録状態を割り当て、登録済みキャラのホバーも停止します。
        /// </summary>
        private void BindRosterTile(int slot, int index)
        {
            Tile tile = _characters[slot];
            UnitParams character = _presenter.Catalog.Characters[index];
            bool selected = character.UnitName == _presenter.Book.Members[_presenter.SelectedMember];
            bool occupied = _presenter.HasMember(character.UnitName) && !selected;
            Bind(tile, character);
            if (tile.RegisteredMarker != null)
            {
                tile.RegisteredMarker.color = _selectedCharacterBorderColor;
                tile.RegisteredMarker.gameObject.SetActive(occupied);
            }

            tile.Portrait.color = occupied ? new Color(1, 1, 1, 0.3f) : Color.white;
            StyleRoster(tile, selected, occupied, false);
            if (_carousel != null)
            {
                _carousel.SetIconSelected(slot, selected || occupied);
            }
        }

        /// <summary>
        /// プロフィールと共有した一覧へInspectorの設定を反映します。
        /// </summary>
        private void ApplyRosterAppearance()
        {
            _carousel.SetIconSpacing(true, _iconSpacing);
            _carousel.SetScrollbarHeight(_scrollbarHeight);
            _carousel.SetScrollbarYOffset(_scrollbarYOffset);
            _carousel.SetRoleTileStyle(_unselectedRoleBackgroundColor, _selectedRoleBackgroundColor, _roleIconColor,
                _unselectedRoleBorderColor, _selectedRoleBorderColor, _roleBorderThickness, _characterBorderThickness, _roleIconSpacing);
            _carousel.RefreshSelection();
        }

        /// <summary>
        /// プロフィール画面と同じ背景グラデーション・色・枠線で一覧を描画します。
        /// </summary>
        private void StyleRoster(Tile tile, bool selected, bool occupied, bool role)
        {
            MouseOverAlphaChanger hover = tile.Background.GetComponent<MouseOverAlphaChanger>();
            hover.enabled = false;
            Color start = role ? (selected ? _selectedRoleBackgroundColor : _unselectedRoleBackgroundColor)
                : selected ? _selectedCharacterBackgroundColor : _unselectedCharacterBackgroundColor;
            Color end = role ? start : selected ? _selectedCharacterBackgroundEndColor : _unselectedCharacterBackgroundEndColor;
            tile.Background.GetComponent<TileBackgroundGradient>().SetGradient(start, end, _characterBackgroundAngle);
            tile.Border.color = role ? (selected ? _selectedRoleBorderColor : _unselectedRoleBorderColor)
                : selected ? _selectedCharacterBorderColor : _unselectedCharacterBorderColor;
            tile.Border.Thickness = Vector2.one * (role ? _roleBorderThickness : _characterBorderThickness);
            hover.CaptureOriginalAlphaValues();
            hover.enabled = _carousel == null && !selected && !occupied;
        }

        /// <summary>
        /// 表示中のロビーだけ動画を再生し、準備中または未登録のカードは静止画を表示します。
        /// </summary>
        private void UpdateLobbyPortraitVideos()
        {
            if (_lobbyPortraitPlayback == null || _lobbyCanvas == null)
            {
                return;
            }

            bool visible = _lobbyCanvas.isActiveAndEnabled && PlayModeSelection.IsSoloPlay &&
                SceneManager.GetActiveScene() == gameObject.scene;
            _lobbyPortraitPlayback.SetVisible(visible);
            if (!visible)
            {
                return;
            }

            int count = Mathf.Min(_members.Length, _lobbyPortraitClips.Length);
            for (int index = 0; index < count; index++)
            {
                if (_members[index].Portrait is LobbyPortraitImage portrait)
                {
                    Texture texture = _lobbyPortraitPlayback.GetTexture(_lobbyPortraitClips[index]);
                    portrait.SetVideoTexture(texture);
                    portrait.enabled = texture != null || portrait.sprite != null;
                    GameObject placeholder = _members[index].Placeholder;
                    if (placeholder != null)
                    {
                        bool showPlaceholder = !portrait.enabled;
                        if (placeholder.activeSelf != showPlaceholder)
                        {
                            placeholder.SetActive(showPlaceholder);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// キャラ画像と名前を更新します。
        /// </summary>
        private static void Bind(Tile tile, UnitParams character, bool formationPortrait = false)
        {
            if (character == null)
            {
                return;
            }

            if (tile.Label != null)
            {
                tile.Label.text = formationPortrait ? character.FormationGivenName : character.UnitName;
            }

            if (formationPortrait && tile.FamilyName != null)
            {
                tile.FamilyName.text = character.FormationFamilyName;
            }

            if (tile.Portrait != null)
            {
                tile.Portrait.sprite = formationPortrait ? character.FormationPortrait :
                    character.ProfileSelectionSprite != null ? character.ProfileSelectionSprite : character.PortraitSprite;
                tile.Portrait.enabled = tile.Portrait.sprite != null;
                if (formationPortrait && tile.Portrait.sprite != null &&
                    tile.Portrait.TryGetComponent(out AspectRatioFitter fitter))
                {
                    Rect spriteRect = tile.Portrait.sprite.rect;
                    fitter.aspectRatio = spriteRect.width / Mathf.Max(1.0f, spriteRect.height);
                }

                if (tile.Placeholder != null)
                {
                    tile.Placeholder.SetActive(formationPortrait && tile.Portrait.sprite == null);
                }
            }
        }

        /// <summary>
        /// カタカナの姓名・ロールと下線を更新し、選択済みカードのホバーを停止します。
        /// </summary>
        private void StylePortrait(Tile tile, bool selected)
        {
            MouseOverAlphaChanger hover = tile.Background.GetComponent<MouseOverAlphaChanger>();
            hover.enabled = false;
            Color background = _isLobby ? Color.clear : _backgroundColor;
            tile.Background.GetComponent<TileBackgroundGradient>().SetGradient(
                background, background * new Color(0.35f, 0.4f, 0.45f, 1), 90);
            StylePortraitText(tile.FamilyName, _portraitFamilyNameColor, _portraitFamilyNameFontSize);
            StylePortraitText(tile.Label, _portraitNameColor, _portraitNameFontSize, true);
            StylePortraitText(tile.Role, _portraitRoleColor, _portraitRoleFontSize);
            StylePortraitRule(tile.FamilyRule);
            StylePortraitRule(tile.NameRule);
            hover.CaptureOriginalAlphaValues(_isLobby ? tile.Background : null);
            hover.enabled = !selected && (_cardDrag == null || !_cardDrag.IsDragging);
        }

        /// <summary>
        /// 編成専用のMediumフォントと縁・影のマテリアルを設定し、追加の太字と詰めた字間を解除します。
        /// </summary>
        /// <param name="fitLongName">
        /// 長い名前だけ最大10％の縮小を許可し、改行や切り落としを防ぐ場合は<c>true</c>です。
        /// </param>
        private void StylePortraitText(TMP_Text text, Color color, float fontSize, bool fitLongName = false)
        {
            if (text == null)
            {
                return;
            }

            if (_portraitFont != null)
            {
                text.font = _portraitFont;
            }

            if (_portraitTextMaterial != null)
            {
                text.fontSharedMaterial = _portraitTextMaterial;
            }

            text.fontStyle = FontStyles.Normal;
            text.fontWeight = FontWeight.Regular;
            text.characterSpacing = 0.0f;
            text.color = color;
            text.fontSize = fontSize;
            text.fontSizeMin = fontSize * 0.9f;
            text.fontSizeMax = fontSize;
            text.enableAutoSizing = fitLongName;
            text.extraPadding = true;
        }

        /// <summary>
        /// 既存の背景グラデーションを使い、下線を左から右へ透明にします。
        /// </summary>
        private void StylePortraitRule(TileBackgroundGradient rule)
        {
            if (rule == null)
            {
                return;
            }

            rule.SetGradient(_portraitRuleColor,
                new Color(_portraitRuleColor.r, _portraitRuleColor.g, _portraitRuleColor.b, 0.0f), 0.0f);
            rule.GetComponent<RectTransform>().SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _portraitRuleThickness);
        }

        /// <summary>
        /// 横並びタブを背景と下線で選択表示し、ロビーの縦タグには従来の外観を適用します。
        /// </summary>
        private void StylePreset(Tile tile, bool selected)
        {
            if (tile.SelectionLine == null)
            {
                Style(tile, selected);
                return;
            }

            MouseOverAlphaChanger hover = tile.Background.GetComponent<MouseOverAlphaChanger>();
            hover.enabled = false;
            Color color = selected ? _selectedPresetTabBackgroundColor : _presetTabBackgroundColor;
            tile.Background.GetComponent<TileBackgroundGradient>().SetGradient(
                new Color(color.r, color.g, color.b, selected ? 0.05f : color.a), color, 90.0f);
            tile.SelectionLine.color = _presetTabAccentColor;
            tile.SelectionLine.gameObject.SetActive(selected);
            hover.CaptureOriginalAlphaValues();
            hover.enabled = !selected && (_cardDrag == null || !_cardDrag.IsDragging);
        }

        /// <summary>
        /// 背景グラデーションと四辺の枠線を描き、選択済みタイルのホバーを停止します。
        /// </summary>
        private void Style(Tile tile, bool selected)
        {
            if (tile.Background == null)
            {
                return;
            }

            MouseOverAlphaChanger hover = tile.Background.GetComponent<MouseOverAlphaChanger>();
            if (hover != null)
            {
                hover.enabled = false;
            }

            Color color = selected ? _selectedBackgroundColor : _backgroundColor;
            TileBackgroundGradient gradient = tile.Background.GetComponent<TileBackgroundGradient>();
            if (gradient != null)
            {
                gradient.SetGradient(color, color * new Color(0.35f, 0.4f, 0.45f, 1), 90);
            }
            else
            {
                tile.Background.color = color;
            }

            if (tile.Border != null)
            {
                tile.Border.color = selected ? _selectedBorderColor : _borderColor;
                tile.Border.Thickness = Vector2.one * _borderThickness;
            }

            if (hover != null)
            {
                hover.CaptureOriginalAlphaValues();
                hover.enabled = !selected && (_cardDrag == null || !_cardDrag.IsDragging);
            }
        }

    }
}
