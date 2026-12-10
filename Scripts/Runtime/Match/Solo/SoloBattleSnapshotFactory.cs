using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Unit;

namespace PranaTactics.Match.Solo
{
    /// <summary>
    /// 実Unitの残りHP、装備性能とAI難易度を簡易戦闘用の数値へ変換します。
    /// </summary>
    internal static class SoloBattleSnapshotFactory
    {
        /// <summary>
        /// 全滅済みのUnitを除き、描画や攻撃を実行せずに残存戦力を取得します。
        /// </summary>
        internal static IReadOnlyList<SoloBattleCombatant> Create(IEnumerable<UnitBehavior> units,
            Func<int, AiDifficultyProfile> getDifficulty)
        {
            var snapshots = new List<SoloBattleCombatant>();
            var selector = new AiWeaponSelector();
            foreach (UnitBehavior unit in units)
            {
                UnitStatus status = unit.GetUnitStatus();
                if (status == null || !status.IsAlive)
                {
                    continue;
                }

                AiDifficultyProfile difficulty = getDifficulty(status.TeamId);
                List<AiWeaponProfile> weapons = selector.BuildProfiles(unit, true, 1.0f);
                weapons.AddRange(selector.BuildProfiles(unit, false, 1.0f));
                AiWeaponProfile selected = null;
                float interval = 1.0f;
                float efficiency = 0.0f;
                foreach (AiWeaponProfile weapon in weapons)
                {
                    if (!weapon.IsUsable || (weapon.UseMode != AiWeaponUseMode.Attack && weapon.UseMode != AiWeaponUseMode.Trap))
                    {
                        continue;
                    }

                    float attackInterval = GetAttackInterval(weapon, difficulty);
                    float power = weapon.ExpectedDamage / attackInterval;
                    if (power > efficiency)
                    {
                        selected = weapon;
                        interval = attackInterval;
                        efficiency = power;
                    }
                }

                float accuracy = Mathf.Clamp(1.0f / (1.0f + difficulty.AimErrorDegrees * 0.1f), 0.1f, 1.0f);
                snapshots.Add(new SoloBattleCombatant(status.PlayerId, status.TeamId, status.CurrentHealth,
                    selected != null ? selected.ExpectedDamage * status.WeaponPowerMultiplier : 0.0f,
                    interval, accuracy,
                    selected != null && selected.IsMain, selected != null ? selected.Slot : -1));
            }

            return snapshots.AsReadOnly();
        }

        /// <summary>
        /// 兵装データの照準・硬直・発射間隔とAIの反応時間を合算します。
        /// </summary>
        private static float GetAttackInterval(AiWeaponProfile weapon, AiDifficultyProfile difficulty)
        {
            float aim = AiReflection.ReadFloat(weapon.Data, 0.0f, "AimTime");
            float recovery = AiReflection.ReadFloat(weapon.Data, 0.0f, "RecoveryTime");
            float fire = AiReflection.ReadFloat(weapon.Data, 0.25f, "FireInterval");
            return Mathf.Max(0.1f, (aim + recovery + fire) * difficulty.FireIntervalMultiplier + difficulty.ReactionTime);
        }
    }
}
