using System;
using System.Collections.Generic;

namespace PranaTactics.Match.Solo
{
    /// <summary>
    /// 簡易戦闘へ渡す、Unityオブジェクトに依存しない残存Unitの能力値です。
    /// </summary>
    public sealed class SoloBattleCombatant
    {
        public int PlayerId { get; }
        public int TeamId { get; }
        public float Health { get; }
        public float AttackPower { get; }
        public float AttackInterval { get; }
        public float Accuracy { get; }
        public bool IsMain { get; }
        public int PranamSlot { get; }

        /// <summary>
        /// 生存UnitのHP、選択兵装とAIの命中率を検証して保存します。
        /// </summary>
        public SoloBattleCombatant(int playerId, int teamId, float health, float attackPower,
            float attackInterval, float accuracy, bool isMain = true, int pranamSlot = -1)
        {
            if (playerId < 0 || teamId < 0 || !IsFinite(health) || health <= 0.0f ||
                !IsFinite(attackPower) || attackPower < 0.0f || !IsFinite(attackInterval) || attackInterval <= 0.0f ||
                !IsFinite(accuracy) || accuracy < 0.0f || accuracy > 1.0f)
            {
                throw new ArgumentOutOfRangeException(nameof(health), "簡易戦闘には有限の生存Unit能力値が必要です。");
            }

            PlayerId = playerId;
            TeamId = teamId;
            Health = health;
            AttackPower = attackPower;
            AttackInterval = attackInterval;
            Accuracy = accuracy;
            IsMain = isMain;
            PranamSlot = pranamSlot;
        }

        /// <summary>
        /// 計算可能な有限値か確認します。
        /// </summary>
        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    /// <summary>
    /// 簡易戦闘中に実際に減少したHPと撃破者を保持します。
    /// </summary>
    public sealed class SoloBattleDamage
    {
        public SoloBattleCombatant Attacker { get; }
        public int TargetId { get; }
        public float Damage { get; }
        public bool IsFatal { get; }

        /// <summary>
        /// 戦績へ反映する一回の攻撃結果を保存します。
        /// </summary>
        internal SoloBattleDamage(SoloBattleCombatant attacker, int targetId, float damage, bool isFatal)
        {
            Attacker = attacker;
            TargetId = targetId;
            Damage = damage;
            IsFatal = isFatal;
        }
    }

    /// <summary>
    /// 一チームへの決着と、戦績更新に必要な差分を保持します。
    /// </summary>
    public sealed class SoloBattleResolution
    {
        public IReadOnlyList<SoloBattleDamage> DamageEvents { get; }
        public IReadOnlyDictionary<int, float> RemainingHealth { get; }
        public bool WasAdjudicated { get; }

        /// <summary>
        /// 外部から書き換えられない確定結果を保存します。
        /// </summary>
        internal SoloBattleResolution(List<SoloBattleDamage> events, Dictionary<int, float> health, bool adjudicated)
        {
            DamageEvents = events.AsReadOnly();
            RemainingHealth = new System.Collections.ObjectModel.ReadOnlyDictionary<int, float>(health);
            WasAdjudicated = adjudicated;
        }
    }

    /// <summary>
    /// 残存AI戦を描画・物理・実時間待機なしで、回数を制限して決着させます。
    /// </summary>
    public sealed class SoloBattleResolver
    {
        /// <summary>
        /// 防御のみの編成や極端なHPでも、計算が継続しないための攻撃回数上限です。
        /// </summary>
        private const int k_MaximumActions = 2048;

        /// <summary>
        /// 通常のソロ編成が持つ最大参加人数です。
        /// </summary>
        private const int k_MaximumCombatants = 20;

        /// <summary>
        /// 攻撃の仮想時刻順に交戦し、上限到達時は残存戦力による判定で決着させます。
        /// </summary>
        /// <remarks>
        /// 地形・移動・弾道・盾の実体は再現しません。生存Unitだけが敵へ攻撃します。
        /// 同じ入力と乱数種では同じ結果になり、入力の列挙順には依存しません。
        /// </remarks>
        public SoloBattleResolution Resolve(IEnumerable<SoloBattleCombatant> combatants, int seed)
        {
            if (combatants == null)
            {
                throw new ArgumentNullException(nameof(combatants));
            }

            var units = new List<SoloBattleCombatant>();
            var health = new Dictionary<int, float>();
            foreach (SoloBattleCombatant unit in combatants)
            {
                if (unit == null || units.Count >= k_MaximumCombatants || health.ContainsKey(unit.PlayerId))
                {
                    throw new ArgumentException("簡易戦闘の参加Unitが不正です。", nameof(combatants));
                }

                units.Add(unit);
                health.Add(unit.PlayerId, unit.Health);
            }

            units.Sort((left, right) => left.PlayerId.CompareTo(right.PlayerId));
            var random = new Random(seed);
            var nextActions = new double[units.Count];
            for (int index = 0; index < units.Count; index++)
            {
                nextActions[index] = units[index].AttackInterval * random.NextDouble();
            }

            var events = new List<SoloBattleDamage>();
            var targets = new List<SoloBattleCombatant>();
            for (int action = 0; action < k_MaximumActions && HasOpponents(units, health); action++)
            {
                int attackerIndex = SelectNextAttacker(units, health, nextActions);
                SoloBattleCombatant attacker = units[attackerIndex];
                nextActions[attackerIndex] += attacker.AttackInterval;
                targets.Clear();
                foreach (SoloBattleCombatant target in units)
                {
                    if (target.TeamId != attacker.TeamId && health[target.PlayerId] > 0.0f)
                    {
                        targets.Add(target);
                    }
                }

                SoloBattleCombatant victim = targets[random.Next(targets.Count)];
                float damage = attacker.AttackPower * attacker.Accuracy;
                if (damage > 0.0f)
                {
                    ApplyDamage(attacker, victim, damage, health, events);
                }
            }

            bool adjudicated = HasOpponents(units, health);
            if (adjudicated)
            {
                Adjudicate(units, health, events, random);
            }

            return new SoloBattleResolution(events, health, adjudicated);
        }

        /// <summary>
        /// 異なるチームの生存者が存在するか確認します。
        /// </summary>
        private static bool HasOpponents(List<SoloBattleCombatant> units, Dictionary<int, float> health)
        {
            int teamId = -1;
            foreach (SoloBattleCombatant unit in units)
            {
                if (health[unit.PlayerId] <= 0.0f)
                {
                    continue;
                }

                if (teamId >= 0 && teamId != unit.TeamId)
                {
                    return true;
                }

                teamId = unit.TeamId;
            }

            return false;
        }

        /// <summary>
        /// 次の仮想行動時刻が最も早い生存Unitを選びます。
        /// </summary>
        private static int SelectNextAttacker(List<SoloBattleCombatant> units, Dictionary<int, float> health, double[] nextActions)
        {
            int selected = -1;
            for (int index = 0; index < units.Count; index++)
            {
                if (health[units[index].PlayerId] > 0.0f &&
                    (selected < 0 || nextActions[index] < nextActions[selected]))
                {
                    selected = index;
                }
            }

            return selected;
        }

        /// <summary>
        /// HPの範囲内でダメージを確定し、死亡後の攻撃と過剰な戦績加算を防ぎます。
        /// </summary>
        private static void ApplyDamage(SoloBattleCombatant attacker, SoloBattleCombatant target, float damage,
            Dictionary<int, float> health, List<SoloBattleDamage> events)
        {
            float previousHealth = health[target.PlayerId];
            health[target.PlayerId] = Math.Max(0.0f, previousHealth - damage);
            float actualDamage = previousHealth - health[target.PlayerId];
            if (actualDamage <= 0.0f)
            {
                return;
            }

            events.Add(new SoloBattleDamage(attacker, target.PlayerId, actualDamage, health[target.PlayerId] <= 0.0f));
        }

        /// <summary>
        /// 膠着時はHPと攻撃効率を合算した最大戦力チームを残し、同点は抽選します。
        /// </summary>
        private static void Adjudicate(List<SoloBattleCombatant> units, Dictionary<int, float> health,
            List<SoloBattleDamage> events, Random random)
        {
            var powers = new SortedDictionary<int, double>();
            foreach (SoloBattleCombatant unit in units)
            {
                if (health[unit.PlayerId] > 0.0f)
                {
                    powers.TryGetValue(unit.TeamId, out double power);
                    powers[unit.TeamId] = power + health[unit.PlayerId] *
                        (1.0 + unit.AttackPower * (double)unit.Accuracy / unit.AttackInterval);
                }
            }

            var candidates = new List<int>();
            double maximum = double.NegativeInfinity;
            foreach (KeyValuePair<int, double> power in powers)
            {
                if (power.Value > maximum)
                {
                    maximum = power.Value;
                    candidates.Clear();
                }

                if (power.Value == maximum)
                {
                    candidates.Add(power.Key);
                }
            }

            int winner = candidates[random.Next(candidates.Count)];
            SoloBattleCombatant attacker = units.Find(unit => unit.TeamId == winner && health[unit.PlayerId] > 0.0f);
            foreach (SoloBattleCombatant victim in units)
            {
                if (victim.TeamId != winner && health[victim.PlayerId] > 0.0f)
                {
                    ApplyDamage(attacker, victim, health[victim.PlayerId], health, events);
                }
            }
        }
    }
}
