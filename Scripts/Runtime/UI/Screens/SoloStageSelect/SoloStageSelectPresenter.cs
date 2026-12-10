using System;
using System.Collections.Generic;
using System.Text;

using PranaTactics.AI.Solo;
using PranaTactics.Match.Solo;
using PranaTactics.Match.Solo.Stages;

namespace PranaTactics.UI.Screens.SoloStageSelect
{
    public readonly struct StageRowPresentation
    {
        public bool IsVisible { get; }
        public bool IsUnlocked { get; }
        public bool IsSelected { get; }
        public string Title { get; }
        public string Status { get; }

        public StageRowPresentation(bool isVisible, bool isUnlocked, bool isSelected, string title, string status)
        {
            IsVisible = isVisible;
            IsUnlocked = isUnlocked;
            IsSelected = isSelected;
            Title = title;
            Status = status;
        }
    }

    /// <summary>
    /// ステージ選択画面へ渡す、描画コンポーネントに依存しない表示データです。
    /// </summary>
    public sealed class StagePagePresentation
    {
        public IReadOnlyList<StageRowPresentation> Rows { get; internal set; }
        public IReadOnlyList<bool> CategoryUnlocked { get; internal set; }
        public int SelectedCategory { get; internal set; }
        public string Difficulty { get; internal set; }
        public string CategoryProgress { get; internal set; }
        public string Title { get; internal set; }
        public string Description { get; internal set; }
        public string Composition { get; internal set; }
        public string PageLabel { get; internal set; }
        public bool CanBegin { get; internal set; }
        public string Status { get; internal set; }
    }

    /// <summary>
    /// カテゴリ・ページ・選択ステージと、進行データからの表示判断を管理します。
    /// </summary>
    public sealed class SoloStageSelectPresenter
    {
        private readonly SoloStageSession _session;
        private readonly AiDifficulty[] _categories;
        private readonly int _rowsPerPage;
        private readonly Func<IReadOnlyList<string>> _readFormation;
        private readonly Action<bool, int> _navigate;
        private readonly Func<bool> _canNavigate;
        private readonly Func<bool> _isChanging;
        private readonly Action _openFormation;
        private IReadOnlyList<int> _categoryIndices = Array.Empty<int>();
        private int _selectedIndex;
        private int _selectedCategory;
        private int _page;

        public bool IsInitialized { get; private set; }

        /// <summary>
        /// 既存の進行・編成・画面遷移を受け取り、UI参照を保持しません。
        /// </summary>
        public SoloStageSelectPresenter(SoloStageSession session, AiDifficulty[] categories, int rowsPerPage,
            Func<IReadOnlyList<string>> readFormation, Action<bool, int> navigate,
            Func<bool> canNavigate, Func<bool> isChanging, Action openFormation)
        {
            _session = session;
            _categories = categories ?? throw new ArgumentNullException(nameof(categories));
            _rowsPerPage = rowsPerPage;
            _readFormation = readFormation ?? throw new ArgumentNullException(nameof(readFormation));
            _navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
            _canNavigate = canNavigate ?? throw new ArgumentNullException(nameof(canNavigate));
            _isChanging = isChanging ?? throw new ArgumentNullException(nameof(isChanging));
            _openFormation = openFormation ?? throw new ArgumentNullException(nameof(openFormation));
        }

        /// <summary>
        /// 最初の未クリアステージがあるカテゴリとページを選びます。
        /// </summary>
        public void Initialize()
        {
            if (_session == null || _session.Stages.Count == 0 || _rowsPerPage <= 0 || _categories.Length != 4)
            {
                throw new InvalidOperationException("ステージ設定または表示枠が未設定です。");
            }

            for (int index = 0; index < _session.Stages.Count; index++)
            {
                if (!_session.IsCleared(index))
                {
                    _selectedIndex = index;
                    break;
                }
            }

            int category = Array.IndexOf(_categories, _session.Stages[_selectedIndex].Difficulty);
            SelectCategory(Math.Max(0, category));
            IsInitialized = true;
        }

        /// <summary>
        /// 初期表示の構成を読み込めない場合は、HOME以外のデータ操作を停止します。
        /// </summary>
        public void MarkUnavailable()
        {
            IsInitialized = false;
        }

        /// <summary>
        /// ページ範囲と解放状態に応じて操作を判定します。
        /// </summary>
        public bool CanExecute(StageSelectAction action, int row)
        {
            if (_isChanging())
            {
                return false;
            }

            if (action == StageSelectAction.Home)
            {
                return _canNavigate();
            }

            if (!IsInitialized)
            {
                return false;
            }

            return action switch
            {
                StageSelectAction.Select => row >= 0 && row < _rowsPerPage && _page * _rowsPerPage + row < _categoryIndices.Count,
                StageSelectAction.Begin => _session.IsUnlocked(_selectedIndex),
                StageSelectAction.PreviousPage => _page > 0,
                StageSelectAction.NextPage => (_page + 1) * _rowsPerPage < _categoryIndices.Count,
                StageSelectAction.SelectDifficulty => row >= 0 && row < _categories.Length && _session.GetCategoryIndices(_categories[row]).Count > 0,
                StageSelectAction.Formation => true,
                _ => false
            };
        }

        /// <summary>
        /// 入力を選択状態へ適用し、画面外の操作は注入されたサービスへ渡します。
        /// </summary>
        public void Execute(StageSelectAction action, int row)
        {
            if (!CanExecute(action, row))
            {
                return;
            }

            switch (action)
            {
                case StageSelectAction.Select:
                    _selectedIndex = _categoryIndices[_page * _rowsPerPage + row];
                    break;
                case StageSelectAction.PreviousPage:
                    _page--;
                    _selectedIndex = _categoryIndices[_page * _rowsPerPage];
                    break;
                case StageSelectAction.NextPage:
                    _page++;
                    _selectedIndex = _categoryIndices[_page * _rowsPerPage];
                    break;
                case StageSelectAction.SelectDifficulty:
                    SelectCategory(row);
                    break;
                case StageSelectAction.Begin:
                    _navigate(true, _selectedIndex);
                    break;
                case StageSelectAction.Home:
                    _navigate(false, _selectedIndex);
                    break;
                case StageSelectAction.Formation:
                    _openFormation();
                    break;
            }
        }

        /// <summary>
        /// カテゴリを変更し、従来どおりその中の最初の未クリア位置へ移動します。
        /// </summary>
        private void SelectCategory(int category)
        {
            _selectedCategory = category;
            _categoryIndices = _session.GetCategoryIndices(_categories[category]);
            if (_categoryIndices.Count == 0)
            {
                throw new InvalidOperationException("選択した難易度にステージがありません。");
            }

            int localIndex = 0;
            for (int index = 0; index < _categoryIndices.Count; index++)
            {
                if (!_session.IsCleared(_categoryIndices[index]))
                {
                    localIndex = index;
                    break;
                }
            }

            _selectedIndex = _categoryIndices[localIndex];
            _page = localIndex / _rowsPerPage;
        }

        /// <summary>
        /// 現在の進行と編成を、Viewがそのまま描画できるデータへ変換します。
        /// </summary>
        public StagePagePresentation Present()
        {
            var rows = new StageRowPresentation[_rowsPerPage];
            for (int row = 0; row < rows.Length; row++)
            {
                int local = _page * _rowsPerPage + row;
                if (local >= _categoryIndices.Count)
                {
                    continue;
                }

                int stageIndex = _categoryIndices[local];
                bool unlocked = _session.IsUnlocked(stageIndex);
                rows[row] = new StageRowPresentation(true, unlocked, stageIndex == _selectedIndex,
                    $"{local + 1:00}  /  {_session.Stages[stageIndex].DisplayName}",
                    _session.IsCleared(stageIndex) ? "CLEAR" : unlocked ? "OPEN" : "LOCKED");
            }

            var unlockedCategories = new bool[_categories.Length];
            for (int index = 0; index < _categories.Length; index++)
            {
                unlockedCategories[index] = _session.IsCategoryUnlocked(_categories[index]);
            }

            int selectedNumber = 0;
            for (int index = 0; index < _categoryIndices.Count; index++)
            {
                if (_categoryIndices[index] == _selectedIndex)
                {
                    selectedNumber = index + 1;
                    break;
                }
            }

            SoloStageDefinition stage = _session.Stages[_selectedIndex];
            bool canBegin = _session.IsUnlocked(_selectedIndex);
            string status = _session.IsDebugUnlockEnabled
                ? "DEBUG / 全ステージ解放中（クリア記録は保存されません）。"
                : !unlockedCategories[_selectedCategory] && _selectedCategory > 0
                ? $"LOCKED / {_categories[_selectedCategory - 1]}の全ステージをクリアすると解放されます。"
                : canBegin ? "勝利で次のステージが解放されます。カテゴリ全クリアで次の難易度へ進めます。"
                : "このカテゴリの先行ステージをクリアすると解放されます。";
            AiDifficulty difficulty = _categories[_selectedCategory];
            return new StagePagePresentation
            {
                Rows = rows,
                CategoryUnlocked = unlockedCategories,
                SelectedCategory = _selectedCategory,
                Difficulty = difficulty.ToString(),
                CategoryProgress = $"CLEAR  {_session.GetCategoryClearCount(difficulty):00} / {_categoryIndices.Count:00}",
                Title = $"{selectedNumber:00}  /  {stage.DisplayName}",
                Description = stage.Description,
                Composition = DescribeComposition(stage.LoadConfiguration().WithPlayerFormation(_readFormation())),
                PageLabel = $"{_page + 1:00} / {(_categoryIndices.Count + _rowsPerPage - 1) / _rowsPerPage:00}",
                CanBegin = canBegin,
                Status = status
            };
        }

        /// <summary>
        /// 既存の編成紹介文を作成します。
        /// </summary>
        private static string DescribeComposition(SoloBattleConfiguration configuration)
        {
            var description = new StringBuilder();
            foreach (SoloBattleTeam team in configuration.Teams)
            {
                description.Append(team.TeamId == 0 ? "味方" : $"敵チーム {team.TeamId}");
                description.Append($"  /  {team.PlayerCount}名\n");
            }

            description.Append("\n敵撃破 +2pt / 最多生存チーム +2pt");
            return description.ToString();
        }
    }
}
