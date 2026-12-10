using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using PranaTactics.Unit;

namespace PranaTactics.UI.Interaction
{
    /// <summary>
    /// 選択状態から独立した一覧、ロール絞り込みとスクロールバーを管理します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterRosterCarousel : MonoBehaviour
    {
        /// <summary>
        /// クリックとドラッグを分ける画面上の移動量です。
        /// </summary>
        private const float k_DragThresholdPixels = 8.0f;

        /// <summary>
        /// 一覧の外へ並べるロールボタンの間隔です。
        /// </summary>
        private const float k_RoleButtonSpacing = 8.0f;

        /// <summary>
        /// 全ロールを表す9点アイコンの一辺のサイズです。
        /// </summary>
        private const float k_AllRoleIconSize = 65.0f;

        /// <summary>
        /// バーのトラックとつまみに使用する固定色です。
        /// </summary>
        private static readonly Color s_inactiveColor = new(0.08f, 0.14f, 0.18f);
        private static readonly Color s_handleColor = new(0.25f, 0.85f, 0.95f);

        /// <summary>
        /// 再利用する表示枠と、それぞれに割り当てたキャラクター番号です。
        /// </summary>
        private readonly List<RectTransform> _items = new();
        private readonly List<int> _indices = new();
        private readonly List<Vector3> _baseScales = new();

        /// <summary>
        /// 表示枠ごとのマウスオーバーと選択状態です。
        /// </summary>
        private readonly List<CharacterRosterIconHover> _iconHovers = new();

        /// <summary>
        /// 絞り込み後の元データ番号とロール選択のボタンです。
        /// </summary>
        private readonly List<int> _filteredIndices = new();
        private readonly List<CharacterRoleFilterClick> _roleButtons = new();
        private readonly List<Graphic> _roleButtonIcons = new();
        private readonly List<TileBorderGraphic> _roleButtonOutlines = new();
        private readonly List<RaycastResult> _hits = new();

        /// <summary>
        /// 表示更新、選択確定と画面の操作許可を所有画面へ委譲します。
        /// </summary>
        private Action<int, int> _bind;
        private Action<int> _select;
        private Func<bool> _canInteract;

        /// <summary>
        /// 所有画面がInspectorで指定したロールボタンのサイズを取得します。
        /// </summary>
        private Func<float> _getRoleButtonSize;
        private float _lastRoleButtonSize = float.NaN;

        /// <summary>
        /// プロフィール画面が指定する半透明タイルの表示設定です。
        /// </summary>
        private bool _useTileStyle;
        private Color _tileBackgroundColor;
        private Color _selectedTileBackgroundColor;
        private Color _tileIconColor;
        private Color _tileBorderColor;
        private Color _selectedTileBorderColor;
        private float _roleButtonSpacing = k_RoleButtonSpacing;
        private float _roleBorderThickness;
        private float _characterBorderThickness;

        /// <summary>
        /// Inspectorから指定されたスクロールバーの高さです。
        /// </summary>
        private float _scrollbarHeight = 16.0f;

        /// <summary>
        /// スクロールバーの標準位置へ加算するY方向の移動量です。
        /// </summary>
        private float _scrollbarYOffset;

        /// <summary>
        /// 一覧と位置案内の表示領域です。
        /// </summary>
        private RectTransform _viewport;
        private RectTransform _navigation;

        /// <summary>
        /// ロールボタンと位置操作、空の一覧の表示です。
        /// </summary>
        private RectTransform _filters;
        private Scrollbar _scrollbar;
        private TMP_Text _emptyLabel;

        /// <summary>
        /// 表示元のキャラクター一覧と現在のロール条件です。
        /// </summary>
        private IReadOnlyList<UnitParams> _characters;
        private UnitParams.CharacterType? _role;
        private Canvas _canvas;
        private int _count;
        private int _visibleCount;
        private float _position;
        private float _target;
        private float _widthRatio;
        private float _heightRatio;
        private float _navigationWidthRatio;
        private Vector2 _center;
        /// <summary>
        /// タイルの実寸に加える余白と、自動配置からの切り替え状態です。
        /// </summary>
        private float _iconSpacing;
        private bool _useCustomIconSpacing;

        private float _step;
        private bool _pressed;
        private bool _dragging;
        private Vector2 _pressScreen;
        private Vector2 _pressLocal;
        private float _pressPosition;
        private float _lastPosition = float.NaN;
        private Vector2 _lastSize;

        private float MaximumPosition => Mathf.Max(0, _count - _visibleCount);

        /// <summary>
        /// 既存のアイコン枠を再利用し、一覧だけをスクロールする操作を構築します。
        /// </summary>
        public void Initialize(IReadOnlyList<RectTransform> items, IReadOnlyList<UnitParams> characters, int visibleCount,
            float width, float height, float navigationWidth, Vector2 center, TMP_FontAsset font,
            Func<UnitParams.CharacterType, Sprite> getRoleIcon, Func<float> getRoleButtonSize,
            Action<int, int> bind, Action<int> select,
            Func<bool> canInteract)
        {
            if (_viewport != null)
            {
                throw new InvalidOperationException("キャラクター一覧は初期化済みです。");
            }

            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            if (getRoleIcon == null)
            {
                throw new ArgumentNullException(nameof(getRoleIcon));
            }

            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _getRoleButtonSize = getRoleButtonSize ?? throw new ArgumentNullException(nameof(getRoleButtonSize));
            _visibleCount = Mathf.Max(1, visibleCount);
            _bind = bind ?? throw new ArgumentNullException(nameof(bind));
            _select = select ?? throw new ArgumentNullException(nameof(select));
            _canInteract = canInteract ?? throw new ArgumentNullException(nameof(canInteract));
            _canvas = GetComponentInParent<Canvas>();
            if (_canvas == null)
            {
                throw new MissingComponentException("キャラクター一覧には親Canvasが必要です。");
            }

            RectTransform container = (RectTransform)transform;
            _widthRatio = width / Mathf.Max(1.0f, container.rect.width);
            _heightRatio = height / Mathf.Max(1.0f, container.rect.height);
            _navigationWidthRatio = navigationWidth / Mathf.Max(1.0f, container.rect.width);
            _center = center - container.rect.center;
            _viewport = CreateRect("Character Drag Viewport", transform);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f);
            foreach (RectTransform item in items)
            {
                Vector2 size = item.rect.size;
                Vector3 scale = item.localScale;
                foreach (Graphic graphic in item.GetComponentsInChildren<Graphic>(true))
                {
                    graphic.raycastTarget = false;
                }

                foreach (ClickBehaviorBase click in item.GetComponentsInChildren<ClickBehaviorBase>(true))
                {
                    click.SetClickEnabled(false);
                }

                item.SetParent(_viewport, false);
                item.anchorMin = Vector2.one * 0.5f;
                item.anchorMax = Vector2.one * 0.5f;
                item.pivot = Vector2.one * 0.5f;
                item.sizeDelta = size;
                _items.Add(item);
                _baseScales.Add(scale);
                _indices.Add(-1);
                CreateIconHover(item);
            }

            CreateNavigation();
            _filters = CreateRect("Character Role Filters", transform);
            CreateRoleButton("All", null, null);
            foreach (UnitParams.CharacterType role in Enum.GetValues(typeof(UnitParams.CharacterType)))
            {
                CreateRoleButton(role.ToString(), role, getRoleIcon(role));
            }

            _emptyLabel = CreateLabel("Empty Roster", _viewport, font);
            _emptyLabel.text = "該当するキャラクターはいません";
            ReloadCharacters();
        }

        /// <summary>
        /// クリック用の描画部品から分離した、一覧内のホバー領域を作成します。
        /// </summary>
        private void CreateIconHover(RectTransform item)
        {
            CanvasGroup group = item.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = item.gameObject.AddComponent<CanvasGroup>();
            }

            RectTransform target = CreateRect("Character Hover Target", item);
            target.anchorMin = Vector2.zero;
            target.anchorMax = Vector2.one;
            target.sizeDelta = Vector2.zero;
            target.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f);
            CharacterRosterIconHover hover = target.gameObject.AddComponent<CharacterRosterIconHover>();
            hover.Initialize(group, () => isActiveAndEnabled && _canInteract() && Application.isFocused && !_pressed);
            _iconHovers.Add(hover);
        }

        /// <summary>
        /// 再利用枠の選択状態を反映し、選択中のキャラのホバーを無効にします。
        /// </summary>
        public void SetIconSelected(int slot, bool isSelected)
        {
            if (slot >= 0 && slot < _iconHovers.Count)
            {
                _iconHovers[slot].SetSelected(isSelected);
            }
        }

        /// <summary>
        /// アイコン間の余白を設定し、タイルの大きさを保って一覧を中央へ配置します。
        /// </summary>
        public void SetIconSpacing(bool useCustomSpacing, float spacing)
        {
            spacing = float.IsNaN(spacing) || float.IsInfinity(spacing) ? 0.0f : spacing;
            if (_useCustomIconSpacing == useCustomSpacing && _iconSpacing == spacing)
            {
                return;
            }

            _useCustomIconSpacing = useCustomSpacing;
            _iconSpacing = spacing;
            _lastPosition = float.NaN;
            if (_scrollbar != null)
            {
                Refresh();
            }
        }

        /// <summary>
        /// キャラ一覧の配置を維持したまま、スクロールバーのY位置を調整します。
        /// </summary>
        public void SetScrollbarYOffset(float offset)
        {
            offset = float.IsNaN(offset) || float.IsInfinity(offset) ? 0.0f : offset;
            if (_scrollbarYOffset == offset)
            {
                return;
            }

            _scrollbarYOffset = offset;
            _lastPosition = float.NaN;
            if (_scrollbar != null)
            {
                Refresh();
            }
        }

        /// <summary>
        /// スクロールバーの高さを設定し、一覧との間隔を保って再配置します。
        /// </summary>
        public void SetScrollbarHeight(float height)
        {
            height = float.IsNaN(height) || float.IsInfinity(height) ? 16.0f : Mathf.Max(1.0f, height);
            if (_scrollbarHeight == height)
            {
                return;
            }

            _scrollbarHeight = height;
            _lastPosition = float.NaN;
            if (_scrollbar != null)
            {
                Refresh();
            }
        }

        /// <summary>
        /// トラックとつまみを使用する横スクロールバーを構築します。
        /// </summary>
        private void CreateNavigation()
        {
            _navigation = CreateRect("Character Scrollbar", transform);
            _navigation.gameObject.AddComponent<Image>().color = s_inactiveColor;
            RectTransform slidingArea = CreateRect("Sliding Area", _navigation);
            slidingArea.anchorMin = Vector2.zero;
            slidingArea.anchorMax = Vector2.one;
            slidingArea.sizeDelta = Vector2.zero;
            RectTransform handle = CreateRect("Handle", slidingArea);
            handle.sizeDelta = Vector2.zero;
            Image image = handle.gameObject.AddComponent<Image>();
            image.color = s_handleColor;
            _scrollbar = _navigation.gameObject.AddComponent<Scrollbar>();
            _scrollbar.handleRect = handle;
            _scrollbar.targetGraphic = image;
            _scrollbar.direction = Scrollbar.Direction.LeftToRight;
            _scrollbar.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            _scrollbar.onValueChanged.AddListener(OnScrollPositionChanged);
        }

        /// <summary>
        /// 各ロールの画像と、すべてを表す9点アイコンを持つ選択ボタンを作成します。
        /// </summary>
        private void CreateRoleButton(string label, UnitParams.CharacterType? role, Sprite sprite)
        {
            RectTransform rect = CreateRect(label, _filters);
            rect.gameObject.AddComponent<Image>();
            CharacterRoleFilterClick button = rect.gameObject.AddComponent<CharacterRoleFilterClick>();
            _roleButtons.Add(button);
            TileBorderGraphic outline = TileBorderGraphic.Create(rect);
            outline.enabled = false;
            _roleButtonOutlines.Add(outline);
            RectTransform iconRect = CreateRect("Role Icon", rect);
            iconRect.sizeDelta = Vector2.zero;
            Graphic icon;
            if (role.HasValue)
            {
                Image image = iconRect.gameObject.AddComponent<Image>();
                image.sprite = sprite;
                image.preserveAspect = true;
                image.enabled = sprite != null;
                icon = image;
                if (sprite == null)
                {
                    Debug.LogWarning($"ロールアイコンが未登録です: {role.Value}", this);
                }
            }
            else
            {
                icon = iconRect.gameObject.AddComponent<NineDotIconGraphic>();
            }

            icon.raycastTarget = false;
            _roleButtonIcons.Add(icon);
            outline.transform.SetAsLastSibling();
            rect.gameObject.AddComponent<MouseOverAlphaChanger>();
            button.Initialize(this, role, _canInteract);
        }

        /// <summary>
        /// 選択キャラクターを変更せず、指定ロールの一覧を先頭から表示します。
        /// </summary>
        /// <param name="role">
        /// 絞り込むロールです。すべて表示する場合は<c>null</c>です。
        /// </param>
        public void SetRoleFilter(UnitParams.CharacterType? role)
        {
            if (_canInteract == null || !_canInteract())
            {
                return;
            }

            _role = role;
            ReloadCharacters();
        }

        /// <summary>
        /// 現在のフィルターを維持してデータを再読み込みします。
        /// </summary>
        public void ReloadCharacters()
        {
            if (_characters == null)
            {
                throw new InvalidOperationException("キャラクター一覧が初期化されていません。");
            }

            CancelGesture();
            _filteredIndices.Clear();
            for (int index = 0; index < _characters.Count; index++)
            {
                UnitParams character = _characters[index];
                if (character != null && (!_role.HasValue || character.Type == _role.Value))
                {
                    _filteredIndices.Add(index);
                }
            }

            _count = _filteredIndices.Count;
            _position = 0;
            _target = 0;
            _lastPosition = float.NaN;
            for (int slot = 0; slot < _indices.Count; slot++)
            {
                _indices[slot] = -1;
            }

            RefreshRoleAppearance();
            Refresh();
        }

        /// <summary>
        /// 半透明タイルの色と間隔を設定し、ロール列とキャラ列の中央を揃えます。
        /// </summary>
        public void SetRoleTileStyle(Color backgroundColor, Color selectedBackgroundColor, Color iconColor, Color borderColor,
            Color selectedBorderColor, float roleBorderThickness, float characterBorderThickness, float spacing)
        {
            spacing = Mathf.Max(0.0f, spacing);
            roleBorderThickness = Mathf.Max(0, roleBorderThickness);
            characterBorderThickness = Mathf.Max(0, characterBorderThickness);
            if (_useTileStyle && _tileBackgroundColor == backgroundColor && _selectedTileBackgroundColor == selectedBackgroundColor && _tileIconColor == iconColor &&
                _tileBorderColor == borderColor && _selectedTileBorderColor == selectedBorderColor &&
                _roleBorderThickness == roleBorderThickness && _characterBorderThickness == characterBorderThickness &&
                _roleButtonSpacing == spacing)
            {
                return;
            }

            _useTileStyle = true;
            _tileBackgroundColor = backgroundColor;
            _selectedTileBackgroundColor = selectedBackgroundColor;
            _roleBorderThickness = roleBorderThickness;
            _characterBorderThickness = characterBorderThickness;
            _tileIconColor = iconColor;
            _tileBorderColor = borderColor;
            _selectedTileBorderColor = selectedBorderColor;
            _roleButtonSpacing = spacing;
            _lastPosition = float.NaN;
            RefreshRoleAppearance();
            Refresh();
        }

        /// <summary>
        /// 現在のロールを強調し、選択中のタイルだけホバー表示を無効にします。
        /// </summary>
        private void RefreshRoleAppearance()
        {
            int active = _role.HasValue ? (int)_role.Value + 1 : 0;
            for (int index = 0; index < _roleButtons.Count; index++)
            {
                MouseOverAlphaChanger hover = _roleButtons[index].GetComponent<MouseOverAlphaChanger>();
                if (index == active)
                {
                    hover.enabled = false;
                }

                _roleButtons[index].GetComponent<Image>().color = _useTileStyle ? (index == active ? _selectedTileBackgroundColor : _tileBackgroundColor)
                    : index == active ? new Color(0.055f, 0.27f, 0.36f, 0.96f) : s_inactiveColor;
                _roleButtonOutlines[index].enabled = _useTileStyle && _roleBorderThickness > 0;
                _roleButtonOutlines[index].Thickness = Vector2.one * _roleBorderThickness;
                _roleButtonOutlines[index].color = index == active ? _selectedTileBorderColor : _tileBorderColor;
                if (_roleButtonIcons[index] != null)
                {
                    _roleButtonIcons[index].color = _useTileStyle ? _tileIconColor
                        : index == active ? s_handleColor : new Color(0.8f, 0.95f, 1.0f);
                }

                hover.CaptureOriginalAlphaValues();
                hover.enabled = index != active;
            }
        }

        /// <summary>
        /// 絞り込まれた一覧内の選択先を取得し、先頭と末尾で停止します。
        /// </summary>
        /// <param name="selectedIndex">
        /// 元のキャラクター一覧における現在の選択番号です。
        /// </param>
        /// <param name="direction">
        /// 前へ移動する場合は負、次へ移動する場合は正の値です。
        /// </param>
        /// <param name="index">
        /// 移動先の元データ番号です。
        /// </param>
        /// <returns>
        /// 絞り込み後の一覧に選択先がある場合は<c>true</c>です。
        /// </returns>
        public bool TryGetRelativeIndex(int selectedIndex, int direction, out int index)
        {
            index = -1;
            if (_count == 0)
            {
                return false;
            }

            int current = _filteredIndices.IndexOf(selectedIndex);
            int next = current < 0 ? (direction < 0 ? _count - 1 : 0)
                : Mathf.Clamp(current + direction, 0, _count - 1);
            index = _filteredIndices[next];
            return true;
        }

        /// <summary>
        /// キーボード選択や保存済み選択の復元時に対象を表示範囲へ移動します。
        /// </summary>
        /// <param name="index">
        /// 元のキャラクター一覧における表示対象の番号です。
        /// </param>
        public void RevealCharacter(int index)
        {
            int filteredIndex = _filteredIndices.IndexOf(index);
            if (filteredIndex < 0)
            {
                return;
            }

            _position = Mathf.Clamp(_position, Mathf.Max(0, filteredIndex - _visibleCount + 1), filteredIndex);
            _position = Mathf.Clamp(_position, 0, MaximumPosition);
            _target = _position;
            Refresh();
        }

        /// <summary>
        /// 選択表示のみ再割り当てし、閲覧位置は変更しません。
        /// </summary>
        public void RefreshSelection()
        {
            for (int slot = 0; slot < _items.Count; slot++)
            {
                if (_indices[slot] >= 0 && _items[slot].gameObject.activeSelf)
                {
                    _bind(slot, _indices[slot]);
                }
            }
        }

        /// <summary>
        /// 操作遮断時はジェスチャーを中止し、左ボタンの押下から解放までを判定します。
        /// </summary>
        private void Update()
        {
            if (_viewport == null || _canvas == null || _canInteract == null)
            {
                return;
            }

            bool canInteract = _canInteract() && Application.isFocused;
            _scrollbar.interactable = canInteract && MaximumPosition > 0;
            foreach (CharacterRoleFilterClick button in _roleButtons)
            {
                button.SetClickEnabled(canInteract);
            }

            if (!canInteract)
            {
                CancelGesture();
                return;
            }

            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            Vector2 screen = Input.mousePosition;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, screen, camera, out Vector2 local);
            if (Input.GetMouseButtonDown(0) && IsPointerOverList(screen))
            {
                _pressed = true;
                _dragging = false;
                _pressScreen = screen;
                _pressLocal = local;
                _pressPosition = _position;
            }

            if (_pressed && (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)))
            {
                UpdateGesture(screen, local);
            }

            if (_pressed && Input.GetMouseButtonUp(0))
            {
                if (_dragging)
                {
                    _target = Mathf.Clamp(Mathf.Round(_position), 0, MaximumPosition);
                }
                else if (IsPointerOverList(screen))
                {
                    HandleClick(screen, camera);
                }

                _pressed = false;
                _dragging = false;
            }

            if (!_pressed)
            {
                _position = Mathf.Lerp(_position, _target, 1.0f - Mathf.Exp(-18.0f * Time.unscaledDeltaTime));
                if (Mathf.Abs(_position - _target) < 0.001f)
                {
                    _position = _target;
                }

            }

            Refresh();
        }

        /// <summary>
        /// 押下中と解放時の位置を反映し、短時間のドラッグも最終位置まで移動します。
        /// </summary>
        private void UpdateGesture(Vector2 screen, Vector2 local)
        {
            _dragging |= Vector2.Distance(screen, _pressScreen) >= k_DragThresholdPixels;
            if (_dragging && _count > _visibleCount)
            {
                _position = Mathf.Clamp(_pressPosition - (local.x - _pressLocal.x) / _step, 0, MaximumPosition);
                _target = _position;
            }
        }

        /// <summary>
        /// モーダルなど別のUIに覆われている場合は入力を受け取りません。
        /// </summary>
        private bool IsPointerOverList(Vector2 screen)
        {
            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, screen, camera))
            {
                return false;
            }

            if (EventSystem.current != null)
            {
                _hits.Clear();
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, _hits);
                if (_hits.Count > 0 && !_hits[0].gameObject.transform.IsChildOf(transform) &&
                    (_hits[0].gameObject.GetComponentInParent<ClickBehaviorBase>() != null ||
                    _hits[0].gameObject.GetComponentInParent<Selectable>() != null))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// アイコンは解放時に選択を確定します。
        /// </summary>
        private void HandleClick(Vector2 screen, Camera camera)
        {
            for (int slot = 0; slot < _items.Count; slot++)
            {
                if (_items[slot].gameObject.activeSelf &&
                    RectTransformUtility.RectangleContainsScreenPoint(_items[slot], screen, camera) &&
                    RectTransformUtility.RectangleContainsScreenPoint(_viewport, screen, camera))
                {
                    _select(_indices[slot]);
                    return;
                }
            }
        }

        /// <summary>
        /// 表示枠を再利用し、一覧とスクロールバーの配置を更新します。
        /// </summary>
        private void Refresh()
        {
            _position = Mathf.Clamp(_position, 0, MaximumPosition);
            RectTransform container = (RectTransform)transform;
            float requestedSize = _getRoleButtonSize();
            float roleButtonSize = float.IsNaN(requestedSize) || float.IsInfinity(requestedSize)
                ? 1.0f : Mathf.Max(1.0f, requestedSize);
            if (_lastPosition == _position && _lastSize == container.rect.size && _lastRoleButtonSize == roleButtonSize)
            {
                return;
            }

            _lastPosition = _position;
            _lastSize = container.rect.size;
            _lastRoleButtonSize = roleButtonSize;
            float width = container.rect.width * _widthRatio;
            float panelHeight = container.rect.height * _heightRatio;
            float scrollbarHeight = Mathf.Min(_scrollbarHeight, Mathf.Max(1.0f, panelHeight - 40.0f));
            float height = Mathf.Max(24.0f, panelHeight - scrollbarHeight - 16.0f);
            _viewport.anchoredPosition = _center + Vector2.up * ((scrollbarHeight + 8.0f) * 0.5f);
            _navigation.anchoredPosition = _center + Vector2.down * (panelHeight * 0.5f - 4.0f - scrollbarHeight * 0.5f)
                + Vector2.up * _scrollbarYOffset;
            _viewport.sizeDelta = new Vector2(width, height);
            _step = width / _visibleCount;
            if (_useCustomIconSpacing && _items.Count > 0)
            {
                float borderPadding = Mathf.Min(_characterBorderThickness + 1.0f, height * 0.45f);
                float availableHeight = _useTileStyle ? Mathf.Max(1.0f, height - borderPadding * 2.0f) : height;
                float fit = Mathf.Min(1.0f, availableHeight / Mathf.Max(1.0f, _items[0].rect.height * _baseScales[0].y));
                float tileWidth = _items[0].rect.width * _baseScales[0].x * fit;
                _step = Mathf.Max(1.0f, tileWidth + _iconSpacing);
            }
            float navigationWidth = container.rect.width * _navigationWidthRatio;
            _navigation.sizeDelta = new Vector2(navigationWidth, scrollbarHeight);

            int first = Mathf.FloorToInt(_position);
            float fraction = _position - first;
            for (int slot = 0; slot < _items.Count; slot++)
            {
                int logical = first + slot - 1;
                bool visible = logical >= 0 && logical < _count;
                int index = visible ? _filteredIndices[logical] : -1;
                _items[slot].gameObject.SetActive(visible);
                float borderPadding = Mathf.Min(_characterBorderThickness + 1.0f, height * 0.45f);
                float availableHeight = _useTileStyle ? Mathf.Max(1.0f, height - borderPadding * 2.0f) : height;
                float fit = Mathf.Min(1.0f, availableHeight / Mathf.Max(1.0f, _items[slot].rect.height * _baseScales[slot].y));
                _items[slot].localScale = _baseScales[slot] * fit;
                float itemOffset = _useTileStyle ? _items[slot].rect.width * _items[slot].localScale.x * 0.5f + borderPadding
                    : _step * 0.5f;
                _items[slot].anchoredPosition = new Vector2(-width * 0.5f + (slot - 1.0f - fraction) * _step + itemOffset, 0);
                if (_indices[slot] != index)
                {
                    _indices[slot] = index;
                    if (visible)
                    {
                        _bind(slot, index);
                    }
                }
            }

            AlignNavigationWithIcons(Mathf.Min(_count, _visibleCount), fraction);
            int initialDisplayedCount = Mathf.Min(_characters.Count, _visibleCount);
            float filterWidth = width;
            if (initialDisplayedCount > 0 && _items.Count > initialDisplayedCount)
            {
                RectTransform firstItem = _items[1];
                RectTransform lastItem = _items[initialDisplayedCount];
                filterWidth = (initialDisplayedCount - 1) * _step
                    + firstItem.rect.width * firstItem.localScale.x * 0.5f
                    + lastItem.rect.width * lastItem.localScale.x * 0.5f;
            }

            LayoutRoleFilters(panelHeight, roleButtonSize, filterWidth);
            _scrollbar.size = _count > 0 ? Mathf.Clamp01(_visibleCount / (float)_count) : 1;
            _scrollbar.SetValueWithoutNotify(MaximumPosition > 0 ? _position / MaximumPosition : 0);
            _scrollbar.interactable = _canInteract() && MaximumPosition > 0;
            _navigation.gameObject.SetActive(_count > _visibleCount);
            _emptyLabel.gameObject.SetActive(_count == 0);
        }

        /// <summary>
        /// 表示枠の実寸でキャラ列を中央に寄せ、スクロールバーの両端を合わせます。
        /// </summary>
        /// <remarks>
        /// スクロール中も位置案内が揺れないよう、アイコン一個未満の移動量を除いて幅を求めます。
        /// </remarks>
        private void AlignNavigationWithIcons(int displayedCount, float fraction)
        {
            if (displayedCount <= 0 || _items.Count <= displayedCount)
            {
                _navigation.sizeDelta = new Vector2(0, _navigation.sizeDelta.y);
                return;
            }

            RectTransform first = _items[1];
            RectTransform last = _items[displayedCount];
            float scrollOffset = fraction * _step;
            float left = first.anchoredPosition.x - first.rect.width * first.localScale.x * 0.5f + scrollOffset;
            float right = last.anchoredPosition.x + last.rect.width * last.localScale.x * 0.5f + scrollOffset;
            float offset = -(left + right) * 0.5f;
            foreach (RectTransform item in _items)
            {
                item.anchoredPosition += Vector2.right * offset;
            }

            _navigation.sizeDelta = new Vector2(Mathf.Max(0, right - left), _navigation.sizeDelta.y);
            _viewport.sizeDelta = new Vector2(Mathf.Max(0, right - left), _viewport.sizeDelta.y);
        }

        /// <summary>
        /// 所有画面で指定したサイズを使用して、一覧の上へロール列を配置します。
        /// </summary>
        /// <remarks>
        /// 全キャラ表示時の列と左右端を揃え、ロール絞り込みでは幅とタイルの大きさを維持します。
        /// </remarks>
        private void LayoutRoleFilters(float panelHeight, float requestedSize, float navigationWidth)
        {
            float filterWidth = Mathf.Max(_roleButtons.Count, navigationWidth);
            int gapCount = Mathf.Max(0, _roleButtons.Count - 1);
            float minimumSpacing = gapCount > 0
                ? Mathf.Min(_roleButtonSpacing, (filterWidth - _roleButtons.Count) / gapCount) : 0.0f;
            float buttonSize = Mathf.Min(requestedSize, (filterWidth - gapCount * minimumSpacing) / _roleButtons.Count);
            float spacing = gapCount > 0 ? (filterWidth - _roleButtons.Count * buttonSize) / gapCount : 0.0f;
            _filters.anchoredPosition = _center + Vector2.up * (panelHeight * 0.5f + buttonSize * 0.5f + 8.0f);
            _filters.sizeDelta = new Vector2(filterWidth, buttonSize);
            for (int index = 0; index < _roleButtons.Count; index++)
            {
                RectTransform rect = (RectTransform)_roleButtons[index].transform;
                rect.sizeDelta = Vector2.one * buttonSize;
                rect.anchoredPosition = new Vector2(-filterWidth * 0.5f + buttonSize * 0.5f
                    + index * (buttonSize + spacing), 0);
                if (_roleButtonIcons[index] != null)
                {
                    float iconSize = index == 0 ? k_AllRoleIconSize : buttonSize * 0.9f;
                    _roleButtonIcons[index].rectTransform.sizeDelta = Vector2.one * iconSize;
                }
            }
        }

        /// <summary>
        /// バー操作を一覧位置に反映し、選択キャラクターは変更しません。
        /// </summary>
        private void OnScrollPositionChanged(float value)
        {
            if (!_canInteract() || !Application.isFocused)
            {
                _scrollbar.SetValueWithoutNotify(MaximumPosition > 0 ? _position / MaximumPosition : 0);
                return;
            }

            CancelGesture();
            _position = Mathf.Clamp01(value) * MaximumPosition;
            _target = _position;
            Refresh();
        }

        /// <summary>
        /// 非表示や操作遮断後に以前の押下を持ち越しません。
        /// </summary>
        private void OnDisable()
        {
            CancelGesture();
        }

        /// <summary>
        /// ジェスチャーを中止し、最寄りのアイコン位置へ戻します。
        /// </summary>
        private void CancelGesture()
        {
            if (_pressed)
            {
                _target = Mathf.Clamp(Mathf.Round(_position), 0, MaximumPosition);
            }

            _pressed = false;
            _dragging = false;
        }

        /// <summary>
        /// 親中央を基準にする表示専用のRectTransformを生成します。
        /// </summary>
        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = Vector2.one * 0.5f;
            rect.anchorMax = Vector2.one * 0.5f;
            return rect;
        }

        /// <summary>
        /// スクロールバーの購読を解除します。
        /// </summary>
        private void OnDestroy()
        {
            if (_scrollbar != null)
            {
                _scrollbar.onValueChanged.RemoveListener(OnScrollPositionChanged);
            }

        }

        /// <summary>
        /// 画面のフォントを継承して親矩形に収まる見出しを作成します。
        /// </summary>
        private static TMP_Text CreateLabel(string name, Transform parent, TMP_FontAsset font)
        {
            RectTransform rect = CreateRect(name, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = new Vector2(-8, 0);
            TMP_Text text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = 16;
            text.enableAutoSizing = true;
            text.fontSizeMin = 8;
            text.fontSizeMax = 16;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(0.8f, 0.95f, 1.0f);
            text.raycastTarget = false;
            return text;
        }
    }
}
