using System.Collections.Generic;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Board;
using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// 本人の視認、チームの観測履歴、命中予測と現在の兵装から危険を読み取ります。
    /// </summary>
    /// <remarks>
    /// 潜伏推定では視認を失った後の敵の実位置・向き・移動経路を参照しません。
    /// 最後に観測した速度で到達できる範囲の、直近3経路マス付近の死角だけを候補にします。
    /// </remarks>
    internal sealed class OperatorObservationProvider
    {
        /// <summary>
        /// 観測履歴を潜伏推定へ使用できる最大秒数です。
        /// </summary>
        private const double k_ContactLifetimeSeconds = 5.0;

        /// <summary>
        /// チームが最後に実際に確認した敵の状態です。
        /// </summary>
        private sealed class Contact
        {
            public Vector3 Position { get; set; }
            public Vector3 Direction { get; set; }
            public float Speed { get; set; }
            public double SeenAt { get; set; }
            public bool IsVisible { get; set; }
        }

        /// <summary>
        /// チームごとに分離した最後の観測履歴です。
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, Contact>> _contacts = new();

        /// <summary>
        /// 視認センサーの接続先です。
        /// </summary>
        private readonly Dictionary<UnitBehavior, VisionSensor> _sensors = new();

        /// <summary>
        /// 現在の評価中だけ共有する視認判定結果です。
        /// </summary>
        private readonly Dictionary<(int, int), bool> _sight = new();

        /// <summary>
        /// 命中予測を取得する作業領域です。
        /// </summary>
        private readonly List<AttackPrediction.ImpactPrediction> _impacts = new();

        /// <summary>
        /// 装備データを既存の射程・消費量モデルへ変換します。
        /// </summary>
        private readonly AiWeaponSelector _weapons = new();

        /// <summary>
        /// 1フェイズ内で変化しない、ユニット・選択スロット別の兵装設定です。
        /// </summary>
        private readonly Dictionary<(UnitBehavior, bool, int), List<AiWeaponProfile>> _weaponProfiles = new();

        /// <summary>
        /// 現在のチーム情報から、人間の操作対象に関係する危険を作成します。
        /// </summary>
        internal List<OperatorRisk> Build(UnitManager units, int teamId, int focusId, double now)
        {
            _sight.Clear();
            var allies = new List<UnitBehavior>();
            var enemies = new List<UnitBehavior>();
            foreach (UnitBehavior unit in units.GetAllUnitBehaviors())
            {
                if (!IsAlive(unit))
                {
                    continue;
                }
                if (unit.GetTeamId() == teamId)
                {
                    allies.Add(unit);
                }
                else
                {
                    enemies.Add(unit);
                }
            }
            Dictionary<int, Contact> contacts = UpdateContacts(teamId, allies, enemies, now);
            var risks = new List<OperatorRisk>();
            foreach (UnitBehavior subject in allies)
            {
                if ((focusId >= 0 && subject.PlayerId != focusId) ||
                    (focusId < 0 && units.IsAIControlledUnit(subject.PlayerId)))
                {
                    continue;
                }
                var visible = new HashSet<int>();
                var ready = new List<int>();
                foreach (UnitBehavior enemy in enemies)
                {
                    if (CanSee(subject, enemy))
                    {
                        visible.Add(enemy.PlayerId);
                    }
                    if (CanSee(enemy, subject) && CanAttackNow(enemy, subject))
                    {
                        ready.Add(enemy.PlayerId);
                    }
                }
                var ambushers = new List<int>();
                foreach (var pair in contacts)
                {
                    if (!pair.Value.IsVisible && IsAmbushPossible(subject, pair.Value, now))
                    {
                        ambushers.Add(pair.Key);
                    }
                }
                risks.AddRange(OperatorRiskRules.Build(teamId, subject.PlayerId,
                    CollectAttackers(units, subject, enemies), visible, ready, ambushers));
            }
            return risks;
        }

        /// <summary>
        /// フェイズ終了時に観測履歴を解除します。
        /// </summary>
        internal void Reset()
        {
            _contacts.Clear();
            _sensors.Clear();
            _sight.Clear();
            _impacts.Clear();
            _weaponProfiles.Clear();
        }

        /// <summary>
        /// チーム全員が見失った時刻と、最後に実際に見えていた位置を保持します。
        /// </summary>
        private Dictionary<int, Contact> UpdateContacts(int teamId, List<UnitBehavior> allies,
            List<UnitBehavior> enemies, double now)
        {
            if (!_contacts.TryGetValue(teamId, out Dictionary<int, Contact> contacts))
            {
                contacts = new Dictionary<int, Contact>();
                _contacts.Add(teamId, contacts);
            }
            var remaining = new HashSet<int>();
            foreach (UnitBehavior enemy in enemies)
            {
                remaining.Add(enemy.PlayerId);
                bool seen = allies.Exists(ally => CanSee(ally, enemy));
                if (!contacts.TryGetValue(enemy.PlayerId, out Contact contact))
                {
                    if (!seen)
                    {
                        continue;
                    }
                    contact = new Contact();
                    contacts.Add(enemy.PlayerId, contact);
                }
                contact.IsVisible = seen;
                if (!seen)
                {
                    continue;
                }
                Vector3 position = enemy.GetMicroUnitBehavior().transform.position;
                Vector3 movement = position - contact.Position;
                movement.y = 0.0f;
                double elapsed = now - contact.SeenAt;
                if (contact.SeenAt > 0.0 && elapsed > 0.001 && elapsed < 0.5 && movement.sqrMagnitude > 0.0001f)
                {
                    contact.Direction = movement.normalized;
                }
                contact.Speed = Mathf.Max(0.0f, enemy.GetUnitStatus().CurrentMoveSpeed);
                contact.Position = position;
                contact.SeenAt = now;
            }
            var removed = new List<int>();
            foreach (var pair in contacts)
            {
                if (!remaining.Contains(pair.Key) || now - pair.Value.SeenAt > k_ContactLifetimeSeconds)
                {
                    removed.Add(pair.Key);
                }
            }
            foreach (int id in removed)
            {
                contacts.Remove(id);
            }
            return contacts;
        }

        /// <summary>
        /// 弾数ではなく、遮蔽物に阻まれていない有効な攻撃元を収集します。
        /// </summary>
        private HashSet<int> CollectAttackers(UnitManager units, UnitBehavior subject, List<UnitBehavior> enemies)
        {
            var attackers = new HashSet<int>();
            AttackPrediction prediction = subject.GetAttackPrediction();
            if (prediction != null)
            {
                prediction.CollectOperatorImpacts(_impacts);
                foreach (AttackPrediction.ImpactPrediction impact in _impacts)
                {
                    Vector3 trajectory = impact.PredictedImpactPosition - impact.SourcePosition;
                    if (units.TryGetUnit(impact.AttackerPlayerId, out UnitBehavior attacker) &&
                        attacker.GetTeamId() != subject.GetTeamId() &&
                        AiProjectileClearance.HasClearPath(impact.SourcePosition, trajectory, trajectory.magnitude, 0.03f))
                    {
                        attackers.Add(impact.AttackerPlayerId);
                    }
                }
            }
            foreach (UnitBehavior enemy in enemies)
            {
                PranamManager manager = GetPranams(enemy);
                if (manager != null &&
                    ((manager.MainPranamBehavior != null && manager.MainPranamBehavior.HasOperatorMeleeThreat(subject)) ||
                     (manager.SubPranamBehavior != null && manager.SubPranamBehavior.HasOperatorMeleeThreat(subject))) &&
                    HasClearBodyLine(enemy, subject))
                {
                    attackers.Add(enemy.PlayerId);
                }
            }
            return attackers;
        }

        /// <summary>
        /// 選択中の攻撃兵装が、対象選択を必要とせず今すぐ使用できるか確認します。
        /// </summary>
        private bool CanAttackNow(UnitBehavior enemy, UnitBehavior subject)
        {
            PranamManager manager = GetPranams(enemy);
            TacticalMapUnitBehavior sourceMap = enemy.GetTacticalMapUnitBehavior();
            TacticalMapUnitBehavior targetMap = subject.GetTacticalMapUnitBehavior();
            BoardManager board = BoardManager.Instance;
            if (manager == null || sourceMap == null || targetMap == null || board == null)
            {
                return false;
            }
            Vector3 offset = sourceMap.transform.position - targetMap.transform.position;
            offset.y = 0.0f;
            foreach (bool isMain in new[] { true, false })
            {
                PranamBehavior behavior = isMain ? manager.MainPranamBehavior : manager.SubPranamBehavior;
                PranamBase active = behavior != null ? behavior.GetActiveRuntimePranam() : null;
                if (active == null || !active.IsRuntimeReady)
                {
                    continue;
                }
                var profileKey = (enemy, isMain, behavior.SelectedSlotIndex);
                if (!_weaponProfiles.TryGetValue(profileKey, out List<AiWeaponProfile> profiles) || profiles.Count == 0)
                {
                    profiles = _weapons.BuildProfiles(enemy, isMain, board.CellsToDistance(1.0f));
                    _weaponProfiles[profileKey] = profiles;
                }
                foreach (AiWeaponProfile weapon in profiles)
                {
                    if (weapon.Slot == behavior.SelectedSlotIndex && weapon.IsUsable &&
                        weapon.UseMode == AiWeaponUseMode.Attack && weapon.ExpectedDamage > 0.0f &&
                        offset.magnitude >= weapon.MinimumRange && offset.magnitude <= weapon.MaximumRange &&
                        behavior.CanUsePranam(weapon.RequiredActionPointCost, weapon.PranaCost) &&
                        (!(weapon.Data is AttackerPranamData) || HasClearBodyLine(enemy, subject)) &&
                        AiVisibilityEvaluator.HasClearFireLane(enemy, subject, weapon))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 最後の移動能力で進路付近の未視認地点へ到達できるか、短い将来だけを推定します。
        /// </summary>
        private bool IsAmbushPossible(UnitBehavior subject, Contact contact, double now)
        {
            BoardManager board = BoardManager.Instance;
            UnitStatus status = subject.GetUnitStatus();
            VisionSensor sensor = GetSensor(subject);
            if (board == null || sensor == null || !status.HasMigrationPath ||
                now - contact.SeenAt > k_ContactLifetimeSeconds)
            {
                return false;
            }
            Vector3 previous = subject.GetMicroUnitBehavior().transform.position;
            float routeDistance = 0.0f;
            for (int index = 0; index < Mathf.Min(3, status.MigrationPath.Count); index++)
            {
                Vector2Int cell = status.MigrationPath[index];
                if (!board.TryGetMicroPhaseSurfacePosition(cell, out Vector3 routePoint))
                {
                    continue;
                }
                routeDistance += Vector3.Distance(previous, routePoint);
                previous = routePoint;
                float arrival = routeDistance / Mathf.Max(0.1f, status.CurrentMoveSpeed);
                if (arrival > 2.0f)
                {
                    break;
                }
                var candidates = board.GetAdjacentHexCellCoordinates(cell.x, cell.y);
                candidates.Add(cell);
                foreach (Vector2Int candidate in candidates)
                {
                    if (!board.TryGetMicroPhaseSurfacePosition(candidate, out Vector3 position))
                    {
                        continue;
                    }
                    Vector3 delta = position - contact.Position;
                    delta.y = 0.0f;
                    float radius = Mathf.Max(0.5f, contact.Speed * (float)(now - contact.SeenAt + arrival));
                    if (delta.magnitude > radius ||
                        (contact.Direction.sqrMagnitude > 0.01f && delta.magnitude > 1.0f &&
                         Vector3.Dot(delta.normalized, contact.Direction) < -0.25f))
                    {
                        continue;
                    }
                    Vector3 chest = position + Vector3.up;
                    if (!sensor.CanObservePositionForOperator(chest) &&
                        !Physics.CheckCapsule(position + Vector3.up * 0.35f, position + Vector3.up * 1.5f,
                            0.3f, LayerMask.GetMask("Wall"), QueryTriggerInteraction.Ignore))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 同じ評価中に同じ視認照会を繰り返さないようにします。
        /// </summary>
        private bool CanSee(UnitBehavior observer, UnitBehavior target)
        {
            var key = (observer.PlayerId, target.PlayerId);
            if (!_sight.TryGetValue(key, out bool visible))
            {
                VisionSensor sensor = GetSensor(observer);
                visible = sensor != null && sensor.CanObserveForOperator(target.GetMicroUnitBehavior());
                _sight.Add(key, visible);
            }
            return visible;
        }

        /// <summary>
        /// ユニットの視認センサーを取得します。
        /// </summary>
        private VisionSensor GetSensor(UnitBehavior unit)
        {
            if (!_sensors.TryGetValue(unit, out VisionSensor sensor) || sensor == null)
            {
                sensor = unit.GetMicroUnitBehavior().GetComponentInChildren<VisionSensor>(true);
                _sensors[unit] = sensor;
            }
            return sensor;
        }

        /// <summary>
        /// Micro側の兵装管理への接続を取得します。
        /// </summary>
        private static PranamManager GetPranams(UnitBehavior unit)
        {
            return unit.GetMicroUnitBehavior().GetComponentInChildren<PranamManager>(true);
        }

        /// <summary>
        /// 壁を挟んだ相手への攻撃を候補から除外します。
        /// </summary>
        private static bool HasClearBodyLine(UnitBehavior source, UnitBehavior target)
        {
            Vector3 origin = source.GetMicroUnitBehavior().transform.position + Vector3.up;
            Vector3 destination = target.GetMicroUnitBehavior().transform.position + Vector3.up;
            Vector3 offset = destination - origin;
            return AiProjectileClearance.HasClearPath(origin, offset, offset.magnitude, 0.03f);
        }

        /// <summary>
        /// 観測と支援が可能な生存中のMicroユニットか確認します。
        /// </summary>
        private static bool IsAlive(UnitBehavior unit)
        {
            return unit != null && unit.GetUnitStatus() != null && unit.GetUnitStatus().IsAlive &&
                unit.GetMicroUnitBehavior() != null && unit.GetMicroUnitBehavior().gameObject.activeInHierarchy;
        }
    }
}
