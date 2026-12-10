using System;
using UnityEngine;
using UnityEngine.Serialization;

using PranaTactics.AI.Solo;

namespace PranaTactics.Match.Solo
{
    /// <summary>
    /// ソロステージの難易度ごとに味方AIと敵AIの戦闘倍率を保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Solo/AI Combat Settings")]
    public sealed class SoloAiCombatSettings : ScriptableObject
    {
        [Serializable]
        private sealed class DifficultyMultipliers
        {
            [Min(0.01f)]
            [SerializeField]
            private float _allyHealth = 1.0f;

            [Min(0.0f)]
            [FormerlySerializedAs("_allyAttack")]
            [Tooltip("味方AIの兵装攻撃力とシールド防御力に共通の倍率です。")]
            [SerializeField]
            private float _allyAttackAndDefense = 1.0f;

            [Min(0.01f)]
            [SerializeField]
            private float _enemyHealth = 1.0f;

            [Min(0.0f)]
            [FormerlySerializedAs("_enemyAttack")]
            [Tooltip("敵AIの兵装攻撃力とシールド防御力に共通の倍率です。")]
            [SerializeField]
            private float _enemyAttackAndDefense = 1.0f;

            /// <summary>
            /// 指定された陣営のHPと兵装の攻撃力・防御力の倍率を返します。
            /// </summary>
            public (float Health, float WeaponPower) GetMultipliers(bool isAlly)
            {
                return isAlly ? (_allyHealth, _allyAttackAndDefense) : (_enemyHealth, _enemyAttackAndDefense);
            }
        }

        [SerializeField]
        private DifficultyMultipliers _easy = new();

        [SerializeField]
        private DifficultyMultipliers _normal = new();

        [SerializeField]
        private DifficultyMultipliers _hard = new();

        [SerializeField]
        private DifficultyMultipliers _disaster = new();

        /// <summary>
        /// ステージの難易度に対応する陣営別の倍率を返します。
        /// </summary>
        internal (float Health, float WeaponPower) GetMultipliers(AiDifficulty difficulty, bool isAlly)
        {
            DifficultyMultipliers multipliers = difficulty switch
            {
                AiDifficulty.Easy => _easy,
                AiDifficulty.Normal => _normal,
                AiDifficulty.Hard => _hard,
                AiDifficulty.Disaster => _disaster,
                _ => null
            };
            return multipliers?.GetMultipliers(isAlly) ?? (1.0f, 1.0f);
        }
    }
}
