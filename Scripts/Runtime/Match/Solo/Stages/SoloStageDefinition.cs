using System;
using UnityEngine;

using PranaTactics.AI.Solo;

namespace PranaTactics.Match.Solo.Stages
{
    /// <summary>
    /// ステージの識別子、紹介文とソロ編成JSONを保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Solo/Stage")]
    public sealed class SoloStageDefinition : ScriptableObject
    {
        [SerializeField]
        private string _stageId;

        [SerializeField]
        private string _displayName;

        [TextArea(3, 8)]
        [SerializeField]
        private string _description;

        /// <summary>
        /// このステージを表示する難易度カテゴリです。
        /// </summary>
        [SerializeField]
        private AiDifficulty _difficulty;

        [SerializeField]
        private TextAsset _battleConfiguration;

        public AiDifficulty Difficulty => _difficulty;
        public string StageId => _stageId;
        public string DisplayName => _displayName;
        public string Description => _description;

        /// <summary>
        /// ステージの設定を検証し、編成を取得します。
        /// </summary>
        public SoloBattleConfiguration LoadConfiguration()
        {
            if (string.IsNullOrWhiteSpace(_stageId) ||
                string.IsNullOrWhiteSpace(_displayName) || _battleConfiguration == null)
            {
                throw new InvalidOperationException($"ステージ設定が不足しています: {name}");
            }

            SoloBattleConfiguration configuration = SoloBattleConfiguration.Parse(_battleConfiguration.text);
            if ((_difficulty != AiDifficulty.Easy && _difficulty != AiDifficulty.Normal &&
                _difficulty != AiDifficulty.Hard && _difficulty != AiDifficulty.Disaster) ||
                configuration.EnemyAi?.Difficulty != _difficulty)
            {
                throw new InvalidOperationException($"ステージカテゴリと敵AI難易度が一致しません: {name}");
            }

            return configuration;
        }
    }
}
