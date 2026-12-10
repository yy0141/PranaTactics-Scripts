using System;
using System.Collections.Generic;

using PranaTactics.AI.Solo;

namespace PranaTactics.Match.Solo.Stages
{
    /// <summary>
    /// ステージ選択、解放状態と試合のクリア記録を接続します。
    /// </summary>
    public sealed class SoloStageSession
    {
        private readonly SoloStageCatalog _catalog;
        private readonly SoloStageProgress _progress;
        private readonly IReadOnlyList<string> _stageIds;

        /// <summary>
        /// 難易度ごとにカタログのステージ番号を保持します。
        /// </summary>
        private readonly Dictionary<AiDifficulty, IReadOnlyList<int>> _categoryIndices = new();
        private int _selectedIndex = -1;
        private bool _isBattleStarted;

        /// <summary>
        /// 進行記録から独立した全ステージ解放状態を取得します。
        /// </summary>
        private readonly Func<bool> _areAllStagesUnlocked;

        /// <summary>
        /// 開始時点で全解放されていたデバッグ試合の記録を抑止します。
        /// </summary>
        private bool _isDebugBattle;

        public IReadOnlyList<SoloStageDefinition> Stages => _catalog.Stages;
        public SoloStageDefinition SelectedStage => _selectedIndex < 0 ? null : Stages[_selectedIndex];
        public bool IsDebugUnlockEnabled => _areAllStagesUnlocked?.Invoke() == true;

        /// <summary>
        /// ステージと進行保存先、および任意のデバッグ解放状態の取得元を受け取ります。
        /// </summary>
        /// <param name="areAllStagesUnlocked">
        /// 全解放の切り替えを取得する関数です。未指定の場合は保存済みの進行だけを使用します。
        /// </param>
        public SoloStageSession(
            SoloStageCatalog catalog,
            ISoloStageProgressStore store,
            Func<bool> areAllStagesUnlocked = null)
        {
            _catalog = catalog != null ? catalog : throw new ArgumentNullException(nameof(catalog));
            _progress = new SoloStageProgress(store);
            _areAllStagesUnlocked = areAllStagesUnlocked;
            var identifiers = new List<string>();
            foreach (SoloStageDefinition stage in catalog.Stages)
            {
                identifiers.Add(stage.StageId);
            }

            _stageIds = identifiers.AsReadOnly();
            foreach (SoloStageDefinition stage in catalog.Stages)
            {
                if (_categoryIndices.ContainsKey(stage.Difficulty))
                {
                    continue;
                }

                var indices = new List<int>();
                for (int index = 0; index < catalog.Stages.Count; index++)
                {
                    if (catalog.Stages[index].Difficulty == stage.Difficulty)
                    {
                        indices.Add(index);
                    }
                }

                _categoryIndices.Add(stage.Difficulty, indices.AsReadOnly());
            }
        }

        /// <summary>
        /// 難易度カテゴリに属するステージ番号を取得します。
        /// </summary>
        public IReadOnlyList<int> GetCategoryIndices(AiDifficulty difficulty)
        {
            return _categoryIndices.TryGetValue(difficulty, out IReadOnlyList<int> indices)
                ? indices : Array.Empty<int>();
        }

        /// <summary>
        /// カテゴリの最初のステージを開始できる場合にカテゴリを解放します。
        /// </summary>
        public bool IsCategoryUnlocked(AiDifficulty difficulty)
        {
            IReadOnlyList<int> indices = GetCategoryIndices(difficulty);
            return indices.Count > 0 && IsUnlocked(indices[0]);
        }

        /// <summary>
        /// 選択中カテゴリのクリア数を取得します。
        /// </summary>
        public int GetCategoryClearCount(AiDifficulty difficulty)
        {
            int cleared = 0;
            foreach (int index in GetCategoryIndices(difficulty))
            {
                if (IsCleared(index))
                {
                    cleared++;
                }
            }

            return cleared;
        }

        /// <summary>
        /// 指定されたステージの解放状態を取得します。
        /// </summary>
        public bool IsUnlocked(int index)
        {
            return index >= 0 && index < _stageIds.Count &&
                (IsDebugUnlockEnabled || _progress.IsUnlocked(_stageIds, index));
        }

        /// <summary>
        /// 指定されたステージのクリア状態を取得します。
        /// </summary>
        public bool IsCleared(int index)
        {
            return _progress.IsCleared(_stageIds[index]);
        }

        /// <summary>
        /// 解放済みステージだけを選択します。
        /// </summary>
        public void Select(int index)
        {
            if (!IsUnlocked(index))
            {
                throw new InvalidOperationException("未解放のステージは開始できません。");
            }

            _selectedIndex = index;
            _isBattleStarted = false;
        }

        /// <summary>
        /// 選択を解除し、途中退出の試合を終了します。
        /// </summary>
        public void ClearSelection()
        {
            _selectedIndex = -1;
            _isBattleStarted = false;
        }

        /// <summary>
        /// 選択中の編成を読み込み、今回の試合の記録を開始します。
        /// </summary>
        public SoloBattleConfiguration BeginBattle()
        {
            if (SelectedStage == null || !IsUnlocked(_selectedIndex))
            {
                throw new InvalidOperationException("開始するステージが選択されていません。");
            }

            SoloBattleConfiguration configuration = SelectedStage.LoadConfiguration();
            _isDebugBattle = IsDebugUnlockEnabled;
            _isBattleStarted = true;
            return configuration;
        }

        /// <summary>
        /// 開始済みの通常試合の結果を一度だけ記録します。
        /// </summary>
        /// <remarks>
        /// 開始時または結果確定時に全ステージ解放が有効な試合は進行データへ記録しません。
        /// </remarks>
        public void RecordResult(bool hasWon)
        {
            if (!_isBattleStarted)
            {
                return;
            }

            _isBattleStarted = false;
            if (_isDebugBattle || IsDebugUnlockEnabled)
            {
                return;
            }

            _progress.RecordResult(_stageIds, _selectedIndex, hasWon);
        }
    }
}
