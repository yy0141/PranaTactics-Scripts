using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// ソロ・マルチ共通のユニット一覧を行動力の左右に表示し、人数に応じて敵を最大2行へ配置します。
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class TeamRosterView : MonoBehaviour
    {
        [SerializeField]
        private RectTransform _actionPointsPanel;

        [SerializeField]
        private RectTransform _minimapPanel;

        [SerializeField]
        private RectTransform _turnPanel;

        [SerializeField, Min(0.0f)]
        private float _screenMargin = 16.0f;

        [SerializeField, Min(0.0f)]
        private float _panelGap = 6.0f;

        [SerializeField]
        private RectTransform _alliesRoot;

        [SerializeField]
        private RectTransform _enemiesRoot;

        [SerializeField]
        private TeamRosterIconView _iconPrefab;

        [SerializeField, Min(1.0f)]
        private float _iconSize = 44.0f;

        /// <summary>
        /// 敵アイコンを2行へ切り替える基準となるサイズです。
        /// </summary>
        [Min(1.0f)]
        [SerializeField]
        private float _minimumIconSize = 32.0f;

        /// <summary>
        /// 敵アイコンを2行にした場合の上下の間隔です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _rowSpacing = 6.0f;

        [SerializeField, Min(0.0f)]
        private float _spacing = 6.0f;

        private readonly Dictionary<int, TeamRosterIconView> _icons = new();

        private readonly HashSet<int> _seenPlayerIds = new();

        private readonly List<int> _removedPlayerIds = new();

        private readonly List<TeamRosterIconView> _allies = new();

        private readonly List<TeamRosterIconView> _enemies = new();

        private readonly Vector3[] _turnCorners = new Vector3[4];

        private readonly Vector3[] _minimapCorners = new Vector3[4];

        private Vector3 _availableLeft;

        private Vector3 _availableRight;

        private bool _hasAvailableBounds;

        private readonly Vector3[] _panelCorners = new Vector3[4];

        private readonly TeamRosterPresenter _presenter = new();

        /// <summary>
        /// 両陣営の表示サイズを揃える共通の計算座標です。
        /// </summary>
        private RectTransform _layoutSpace;

        /// <summary>
        /// 共通座標での敵味方のアイコンサイズです。
        /// </summary>
        private float _sharedIconSize;

        /// <summary>
        /// 共通座標でのアイコン間隔です。
        /// </summary>
        private float _sharedSpacing;

        /// <summary>
        /// 敵アイコンの上段へ配置する人数です。
        /// </summary>
        private int _enemyColumns;

        /// <summary>
        /// HP・死亡・操作引き継ぎ・再生成を、共通のUnitManagerから表示へ同期します。
        /// </summary>
        private void LateUpdate()
        {
            _presenter.Refresh();
            if (_presenter.ManagerChanged)
            {
                ClearIcons();
            }

            if (_iconPrefab == null || _alliesRoot == null || _enemiesRoot == null || _presenter.LocalTeamId < 0)
            {
                return;
            }

            _seenPlayerIds.Clear();
            foreach (UnitStatus status in _presenter.Statuses)
            {
                _seenPlayerIds.Add(status.PlayerId);
                bool isNew = !_icons.TryGetValue(status.PlayerId, out TeamRosterIconView icon);
                bool isAlly = status.TeamId == _presenter.LocalTeamId;

                if (isNew)
                {
                    icon = Instantiate(_iconPrefab, isAlly ? _alliesRoot : _enemiesRoot);
                    icon.name = $"Roster Player {status.PlayerId}";
                    _icons.Add(status.PlayerId, icon);
                }

                icon.Bind(status);
                icon.Refresh(isAlly, GetFrameColor(status.TeamId), isNew);
            }

            RefreshRows();
        }

        /// <summary>
        /// モデルと同じ保存済みチームカラーをアイコンの枠へ適用します。
        /// </summary>
        private Color GetFrameColor(int teamId)
        {
            return GameplayColorSettings.GetTeamColor(teamId);
        }

        /// <summary>
        /// パネルの表示範囲を各行の親座標へ変換し、移動と拡縮に追従させます。
        /// </summary>
        private void AlignRowsToPanel()
        {
            _hasAvailableBounds = false;
            _layoutSpace = _actionPointsPanel != null ? _actionPointsPanel.parent as RectTransform : null;
            if (_layoutSpace == null)
            {
                _layoutSpace = (RectTransform)transform;
            }

            Vector2 allyScale = GetRowScale(_alliesRoot);
            Vector2 enemyScale = GetRowScale(_enemiesRoot);
            _sharedIconSize = Mathf.Min(GetMaximumIconSize(_alliesRoot), GetMaximumIconSize(_enemiesRoot));
            _sharedSpacing = Mathf.Max(0.0f, _spacing) * Mathf.Min(allyScale.x, enemyScale.x);
            _enemyColumns = _enemies.Count;
            if (_actionPointsPanel == null || _actionPointsPanel.parent is not RectTransform)
            {
                FitToFixedRows();
                return;
            }

            AlignPanelToAvailableSpace();
            _actionPointsPanel.GetWorldCorners(_panelCorners);
            AlignRowToPanel(_alliesRoot, true);
            AlignRowToPanel(_enemiesRoot, false);
        }

        /// <summary>
        /// 両陣営で使える幅を共有し、共通サイズを最大化してから行動力パネルの位置を調整します。
        /// </summary>
        private void AlignPanelToAvailableSpace()
        {
            _hasAvailableBounds = false;

            if (_actionPointsPanel.parent is not RectTransform parent)
            {
                return;
            }

            float left = parent.rect.xMin + _screenMargin;
            float right = parent.rect.xMax - _screenMargin;

            if (_turnPanel != null && _turnPanel.gameObject.activeInHierarchy)
            {
                _turnPanel.GetWorldCorners(_turnCorners);

                foreach (Vector3 corner in _turnCorners)
                {
                    left = Mathf.Max(left, parent.InverseTransformPoint(corner).x + _screenMargin);
                }
            }

            if (_minimapPanel != null && _minimapPanel.gameObject.activeInHierarchy)
            {
                _minimapPanel.GetWorldCorners(_minimapCorners);

                foreach (Vector3 corner in _minimapCorners)
                {
                    right = Mathf.Min(right, parent.InverseTransformPoint(corner).x - _screenMargin);
                }
            }

            right = Mathf.Max(left, right);
            Vector3 position = _actionPointsPanel.localPosition;
            float centerOffset = _actionPointsPanel.rect.center.x * _actionPointsPanel.localScale.x;
            Canvas canvas = _actionPointsPanel.GetComponentInParent<Canvas>();
            RectTransform screen = canvas != null ? canvas.rootCanvas.transform as RectTransform : parent;
            float screenCenter = screen != null
                ? parent.InverseTransformPoint(screen.TransformPoint(screen.rect.center)).x
                : parent.rect.center.x;
            float panelWidth = Mathf.Abs(_actionPointsPanel.rect.width * _actionPointsPanel.localScale.x);
            float allyGap = GetPanelGap(_alliesRoot, _allies.Count);
            float enemyGap = GetPanelGap(_enemiesRoot, _enemies.Count);
            float availableWidth = Mathf.Max(0.0f, right - left - panelWidth - allyGap - enemyGap);
            TeamRosterRowLayout layout = TeamRosterLayout.CalculateRows(
                availableWidth, _allies.Count, _enemies.Count, _sharedIconSize, GetMinimumIconSize(), _sharedSpacing);
            _sharedIconSize = layout.IconSize;
            _sharedSpacing = layout.Spacing;
            _enemyColumns = layout.EnemyColumns;
            float leftWidth = panelWidth * 0.5f + allyGap +
                TeamRosterLayout.CalculateRowWidth(_allies.Count, _sharedIconSize, _sharedSpacing);
            float rightWidth = panelWidth * 0.5f + enemyGap +
                TeamRosterLayout.CalculateRowWidth(_enemyColumns, _sharedIconSize, _sharedSpacing);
            float center = TeamRosterLayout.CalculatePanelCenter(left, right, screenCenter, leftWidth, rightWidth);

            position.x = center - centerOffset;
            _actionPointsPanel.localPosition = position;
            _availableLeft = parent.TransformPoint(new Vector3(left, position.y, 0));
            _availableRight = parent.TransformPoint(new Vector3(right, position.y, 0));
            _hasAvailableBounds = true;
        }

        /// <summary>
        /// アイコン列の拡縮を、両陣営で共有する座標へ変換します。
        /// </summary>
        private Vector2 GetRowScale(RectTransform root)
        {
            Vector3 horizontal = _layoutSpace.InverseTransformVector(root.TransformVector(Vector3.right));
            Vector3 vertical = _layoutSpace.InverseTransformVector(root.TransformVector(Vector3.up));
            return new Vector2(
                Mathf.Max(0.0001f, Mathf.Abs(horizontal.x)),
                Mathf.Max(0.0001f, Mathf.Abs(vertical.y)));
        }

        /// <summary>
        /// 設定上限と表示高さの両方に収まるアイコンサイズを求めます。
        /// </summary>
        private float GetMaximumIconSize(RectTransform root)
        {
            Vector2 scale = GetRowScale(root);
            float height = _actionPointsPanel != null
                ? Mathf.Abs(_layoutSpace.InverseTransformVector(
                    _actionPointsPanel.TransformVector(Vector3.up * _actionPointsPanel.rect.height)).y)
                : root.rect.height * scale.y;
            return Mathf.Max(0.0f, Mathf.Min(_iconSize * Mathf.Min(scale.x, scale.y), height));
        }

        /// <summary>
        /// 最小サイズの設定を、敵味方のサイズを計算する共通座標へ変換します。
        /// </summary>
        private float GetMinimumIconSize()
        {
            Vector2 allyScale = GetRowScale(_alliesRoot);
            Vector2 enemyScale = GetRowScale(_enemiesRoot);
            float scale = Mathf.Min(Mathf.Min(allyScale.x, allyScale.y), Mathf.Min(enemyScale.x, enemyScale.y));
            return Mathf.Clamp(_minimumIconSize, 0.0f, Mathf.Max(0.0f, _iconSize)) * scale;
        }

        /// <summary>
        /// 表示人数がいる陣営のパネル間余白を共通座標で求めます。
        /// </summary>
        private float GetPanelGap(RectTransform root, int count)
        {
            if (count == 0)
            {
                return 0.0f;
            }

            return Mathf.Abs(_layoutSpace.InverseTransformVector(
                root.parent.TransformVector(Vector3.right * _panelGap)).x);
        }

        /// <summary>
        /// 行動力パネル未設定時も、既存の両領域へ同じサイズで収めます。
        /// </summary>
        private void FitToFixedRows()
        {
            float maximumSize = _sharedIconSize;
            float spacing = _sharedSpacing;
            FitToFixedColumns(_enemyColumns, maximumSize, spacing);
            if (_enemies.Count > 1 && _sharedIconSize < GetMinimumIconSize())
            {
                _enemyColumns = _enemies.Count / 2 + _enemies.Count % 2;
                FitToFixedColumns(_enemyColumns, maximumSize, spacing);
            }
        }

        /// <summary>
        /// 指定された敵の列数と既存の両領域から共通サイズを計算します。
        /// </summary>
        private void FitToFixedColumns(int enemyColumns, float maximumSize, float spacing)
        {
            _sharedSpacing = spacing;
            float allyWidth = Mathf.Max(0.0f, _alliesRoot.rect.width) * GetRowScale(_alliesRoot).x;
            float enemyWidth = Mathf.Max(0.0f, _enemiesRoot.rect.width) * GetRowScale(_enemiesRoot).x;
            if (_allies.Count > 0)
            {
                _sharedSpacing = Mathf.Min(_sharedSpacing, allyWidth / _allies.Count * 0.15f);
            }

            if (enemyColumns > 0)
            {
                _sharedSpacing = Mathf.Min(_sharedSpacing, enemyWidth / enemyColumns * 0.15f);
            }

            _sharedIconSize = Mathf.Min(
                TeamRosterLayout.CalculateIconSize(allyWidth, _allies.Count, 0, maximumSize, _sharedSpacing),
                TeamRosterLayout.CalculateIconSize(enemyWidth, 0, enemyColumns, maximumSize, _sharedSpacing));
        }

        /// <summary>
        /// 行の内側をパネルの端へ合わせ、中央の高さと表示高さを揃えます。
        /// </summary>
        private void AlignRowToPanel(RectTransform root, bool isAlly)
        {
            if (root == null || root.parent == null)
            {
                return;
            }

            Vector3 minimum = root.parent.InverseTransformPoint(_panelCorners[0]);
            Vector3 maximum = minimum;

            for (int index = 1; index < _panelCorners.Length; index++)
            {
                Vector3 corner = root.parent.InverseTransformPoint(_panelCorners[index]);

                minimum = Vector3.Min(minimum, corner);
                maximum = Vector3.Max(maximum, corner);
            }

            float scaleY = Mathf.Max(0.0001f, Mathf.Abs(root.localScale.y));

            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, (maximum.y - minimum.y) / scaleY);
            root.pivot = new Vector2(isAlly ? 1.0f : 0.0f, 0.5f);
            Vector3 position = root.localPosition;

            position.x = isAlly ? minimum.x - _panelGap : maximum.x + _panelGap;
            position.y = (minimum.y + maximum.y) * 0.5f;
            root.localPosition = position;

            if (_hasAvailableBounds)
            {
                float outer = root.parent.InverseTransformPoint(isAlly ? _availableLeft : _availableRight).x;
                float width = isAlly ? position.x - outer : outer - position.x;

                root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                    Mathf.Max(0, width) / Mathf.Max(0.0001f, Mathf.Abs(root.localScale.x)));
            }
        }

        /// <summary>
        /// 死亡者の表示を保持し、離脱した生存者を除いてプレイヤーID順に並べます。
        /// </summary>
        private void RefreshRows()
        {
            _removedPlayerIds.Clear();
            _allies.Clear();
            _enemies.Clear();

            foreach (KeyValuePair<int, TeamRosterIconView> pair in _icons)
            {
                TeamRosterIconView icon = pair.Value;

                if (!_seenPlayerIds.Contains(pair.Key) && !icon.IsDead)
                {
                    _removedPlayerIds.Add(pair.Key);
                    Destroy(icon.gameObject);
                    continue;
                }

                bool isAlly = icon.TeamId == _presenter.LocalTeamId;

                if (!_seenPlayerIds.Contains(pair.Key))
                {
                    icon.Refresh(isAlly, GetFrameColor(icon.TeamId));
                }

                (isAlly ? _allies : _enemies).Add(icon);
            }

            foreach (int playerId in _removedPlayerIds)
            {
                _icons.Remove(playerId);
            }

            _allies.Sort(ComparePlayerId);
            _enemies.Sort(ComparePlayerId);
            AlignRowsToPanel();
            ArrangeIcons(_allies, _alliesRoot, true);
            ArrangeIcons(_enemies, _enemiesRoot, false);
        }

        /// <summary>
        /// 生成順や被弾に左右されない順序で比較します。
        /// </summary>
        private static int ComparePlayerId(TeamRosterIconView left, TeamRosterIconView right)
        {
            return left.PlayerId.CompareTo(right.PlayerId);
        }

        /// <summary>
        /// 中央の行動力に接する位置から、敵味方で同じ表示サイズと間隔を使用して並べます。
        /// </summary>
        /// <remarks>
        /// 敵の上段は通常時の高さを保ち、2段目だけを下へ追加します。
        /// </remarks>
        private void ArrangeIcons(List<TeamRosterIconView> icons, RectTransform root, bool alignRight)
        {
            if (icons.Count == 0)
            {
                return;
            }

            Vector2 scale = GetRowScale(root);
            Vector2 size = new Vector2(_sharedIconSize / scale.x, _sharedIconSize / scale.y);
            float spacing = _sharedSpacing / scale.x;
            int columns = alignRight ? icons.Count : Mathf.Max(1, _enemyColumns);
            float rowStep = size.y + Mathf.Max(0.0f, _rowSpacing);

            for (int index = 0; index < icons.Count; index++)
            {
                RectTransform rect = icons[index].RectTransform;

                if (rect.parent != root)
                {
                    rect.SetParent(root, false);
                }

                rect.anchorMin = rect.anchorMax = new Vector2(alignRight ? 1.0f : 0.0f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = size;
                rect.gameObject.SetActive(_sharedIconSize > 0.0f);
                int column = index % columns;
                int row = index / columns;
                float offset = size.x * 0.5f + column * (size.x + spacing);

                rect.anchoredPosition = new Vector2(alignRight ? -offset : offset, -row * rowStep);
            }
        }

        /// <summary>
        /// 試合の管理元が入れ替わった場合に、前の試合のアイコンを破棄します。
        /// </summary>
        private void ClearIcons()
        {
            foreach (TeamRosterIconView icon in _icons.Values)
            {
                if (icon != null)
                {
                    Destroy(icon.gameObject);
                }
            }

            _icons.Clear();
        }
    }
}
