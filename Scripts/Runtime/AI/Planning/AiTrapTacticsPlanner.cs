using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Core;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 罠専業、補助型と狙撃手の装備に合わせて、味方と共有する設置・追撃計画を作成します。
    /// </summary>
    internal sealed class AiTrapTacticsPlanner
    {
        /// <summary>
        /// 通常交戦から設置へ切り替えるための最低価値です。
        /// </summary>
        private const float k_MinimumPlacementUtility = 32.0f;

        /// <summary>
        /// 設置先を探す最大座標数です。
        /// </summary>
        private const int k_MaximumPlacementCoordinates = 64;

        /// <summary>
        /// 装備を公開された兵装データから構築します。
        /// </summary>
        private readonly AiWeaponSelector _weapons = new();

        /// <summary>
        /// 観測情報から経路を予測します。
        /// </summary>
        private readonly AiTrapRoutePredictor _routes = new();

        /// <summary>
        /// 一体の敵について同じチーム内で共有する予測です。
        /// </summary>
        private sealed class Forecast
        {
            public AiPublicUnitState Enemy { get; set; }
            public IReadOnlyList<AiTrapRouteSample> Route { get; set; }
        }

        /// <summary>
        /// 設置場所と兵装の評価結果です。
        /// </summary>
        private sealed class Choice
        {
            public Vector2Int Coordinate { get; set; }
            public AiWeaponProfile Weapon { get; set; }
            public AiPublicUnitState Target { get; set; }
            public float Utility { get; set; } = float.NegativeInfinity;
        }

        /// <summary>
        /// 一体の設置候補評価で共有する盤面、装備と予測です。
        /// </summary>
        private sealed class EvaluationContext
        {
            public UnitBehavior Unit { get; set; }
            public AiBoardAdapter Board { get; set; }
            public Vector2Int Start { get; set; }
            public AiTrapRole Role { get; set; }
            public List<AiWeaponProfile> Equipment { get; set; }
            public List<Forecast> Forecasts { get; set; }
            public Dictionary<int, List<AiWeaponProfile>> Profiles { get; set; }
            public Dictionary<(int, Vector2Int), int> Coverage { get; set; }
            public int Climb { get; set; }
            public bool HasImmediateAttack { get; set; }
        }

        /// <summary>
        /// 退避・明示的な攻撃命令を維持しながら、有利な担当者へ設置を割り当てます。
        /// </summary>
        internal void Apply(AiTeamTacticContext context, AiTeamTacticPlan plan, bool hasExplicitAttackOrder)
        {
            BoardTrapManager traps = BoardManager.Instance != null ? BoardManager.Instance.Traps : null;
            if (context?.Board == null || plan == null || traps == null || hasExplicitAttackOrder)
            {
                return;
            }

            int climb = ResolveClimbHeight();
            var profiles = BuildTeamProfiles(context.Snapshot, context.Board);
            bool hasTrapper = false;
            foreach (List<AiWeaponProfile> equipment in profiles.Values)
            {
                hasTrapper |= equipment.Exists(weapon => weapon.IsUsable && weapon.Data is TrapperPranamData);
            }

            if (!hasTrapper)
            {
                return;
            }

            List<Forecast> forecasts = BuildForecasts(context.Board, context.Snapshot, climb);
            var placements = new List<BoardTrapMessage>(traps.CaptureAlliedTraps(context.TeamId));
            var coverage = new Dictionary<(int, Vector2Int), int>();
            foreach (SoloAiAgent agent in context.Agents)
            {
                AiUnitTacticDirective directive = plan.GetDirective(agent.Unit.PlayerId);
                UnitManager units = UnitManager.Instance;
                if (directive == null || directive.SuppressWeaponUse || directive.ForceReposition ||
                    units == null || !units.IsAIWeaponUsageEnabled(agent.Unit.PlayerId))
                {
                    continue;
                }

                Choice choice = Choose(agent.Unit, context.Board, forecasts, placements,
                    profiles, coverage, ResolveClimbHeight(agent.Unit), !units.IsAIMoveEnabled(agent.Unit.PlayerId));
                if (choice.Weapon == null || choice.Utility < k_MinimumPlacementUtility)
                {
                    continue;
                }

                directive.HasTrapPlacement = true;
                directive.TrapCoordinate = choice.Coordinate;
                directive.TrapWeaponDefinitionId = choice.Weapon.WeaponDefinitionId;
                directive.TrapIsMain = choice.Weapon.IsMain;
                directive.TrapSlot = choice.Weapon.Slot;
                directive.TrapPlacementActionPointCost = choice.Weapon.ActionPointCost;
                directive.TrapReturnCoordinate = agent.Unit.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
                directive.HasTrapReturn = AiId.Equals(agent.RoleId, AiRoleIds.Sniper) &&
                    directive.TrapReturnCoordinate != choice.Coordinate;
                directive.Target = choice.Target.Unit;
                directive.HasTargetCoordinate = true;
                directive.TargetCoordinate = choice.Coordinate;
                directive.UseCombatRange = false;
                directive.ReferenceDistanceWeight = 28.0f;
                directive.FormationWeightMultiplier = 0.35f;
                directive.TaskId = AiTeamTaskIds.TrapAmbush;
                TrapperPranamData data = (TrapperPranamData)choice.Weapon.Data;
                placements.Add(new BoardTrapMessage
                {
                    OwnerTeamId = context.TeamId,
                    X = choice.Coordinate.x,
                    Y = choice.Coordinate.y,
                    Floor = context.Board.GetFloor(choice.Coordinate),
                    Range = data.TriggerRange,
                    PrefabPath = data.PrefabResourcePath
                });
            }

            AssignPlannedSupport(context, plan, profiles);
            AssignFollowUp(context, plan, placements);
        }

        /// <summary>
        /// 到着時の最新観測で設置を再評価し、敵が通過済みの計画を取り消します。
        /// </summary>
        internal bool IsPlacementUseful(UnitBehavior unit, AiWorldSnapshot snapshot, AiWeaponProfile weapon,
            bool hasImmediateAttack)
        {
            if (unit == null || BoardManager.Instance?.Traps == null || weapon?.Data is not TrapperPranamData)
            {
                return false;
            }

            var board = new AiBoardAdapter();
            int climb = ResolveClimbHeight(unit);
            var profiles = BuildTeamProfiles(snapshot, board);
            Choice choice = Choose(unit, board, BuildForecasts(board, snapshot, climb),
                BoardManager.Instance.Traps.CaptureAlliedTraps(unit.GetTeamId()), profiles,
                new Dictionary<(int, Vector2Int), int>(), climb, true, weapon, hasImmediateAttack);
            return choice.Weapon != null && choice.Utility >= k_MinimumPlacementUtility;
        }

        /// <summary>
        /// 各味方の兵装構成を一度だけ取得します。敵装備や非公開経路は参照しません。
        /// </summary>
        private Dictionary<int, List<AiWeaponProfile>> BuildTeamProfiles(AiWorldSnapshot snapshot, AiBoardAdapter board)
        {
            var result = new Dictionary<int, List<AiWeaponProfile>>();
            foreach (AiPublicUnitState ally in snapshot.Allies)
            {
                if (ally == null || !ally.IsAlive || ally.Unit == null)
                {
                    continue;
                }

                float spacing = board.GetCellSpacing(ally.MapCoordinate);
                List<AiWeaponProfile> profiles = _weapons.BuildProfiles(ally.Unit, true, spacing);
                profiles.AddRange(_weapons.BuildProfiles(ally.Unit, false, spacing));
                result[ally.PlayerId] = profiles;
            }

            return result;
        }

        /// <summary>
        /// 観測済みの敵を最大六体まで予測し、探索量を制限します。
        /// </summary>
        private List<Forecast> BuildForecasts(AiBoardAdapter board, AiWorldSnapshot snapshot, int climb)
        {
            var allies = new List<Vector2Int>();
            foreach (AiPublicUnitState ally in snapshot.Allies)
            {
                if (ally != null && ally.IsAlive)
                {
                    allies.Add(ally.MapCoordinate);
                }
            }

            var result = new List<Forecast>();
            var candidates = new List<AiPublicUnitState>();
            foreach (AiPublicUnitState enemy in snapshot.Enemies)
            {
                if (enemy == null || enemy.Unit == null || !enemy.IsAlive || enemy.ContactState == AiContactState.Unknown ||
                    enemy.ContactConfidence <= 0.15f || !board.Contains(enemy.MapCoordinate))
                {
                    continue;
                }

                candidates.Add(enemy);
            }

            candidates.Sort((left, right) =>
            {
                float leftDistance = EstimateDistanceToAllies(board, left.MapCoordinate, allies);
                float rightDistance = EstimateDistanceToAllies(board, right.MapCoordinate, allies);
                int distanceOrder = leftDistance.CompareTo(rightDistance);
                return distanceOrder != 0 ? distanceOrder : left.PlayerId.CompareTo(right.PlayerId);
            });
            foreach (AiPublicUnitState enemy in candidates)
            {

                result.Add(new Forecast
                {
                    Enemy = enemy,
                    Route = _routes.Predict(board, enemy.MapCoordinate, enemy.LastObservedDirection,
                        enemy.IsMoving, enemy.ObservedSpeed, enemy.ContactConfidence, allies, climb)
                });
                if (result.Count >= 6)
                {
                    break;
                }
            }

            return result;
        }

        /// <summary>
        /// 予測対象数の上限に達する場合、味方へ接近している観測敵から優先します。
        /// </summary>
        private static float EstimateDistanceToAllies(AiBoardAdapter board, Vector2Int origin,
            List<Vector2Int> allies)
        {
            float distance = float.MaxValue;
            foreach (Vector2Int ally in allies)
            {
                distance = Mathf.Min(distance, board.EstimateCellDistance(origin, ally));
            }

            return distance;
        }

        /// <summary>
        /// 到達可能な設置地点と装備の組み合わせを、攻撃機会・地形・追撃価値で比較します。
        /// </summary>
        private Choice Choose(UnitBehavior unit, AiBoardAdapter board, List<Forecast> forecasts,
            IReadOnlyList<BoardTrapMessage> placements, Dictionary<int, List<AiWeaponProfile>> profiles,
            Dictionary<(int, Vector2Int), int> coverage, int climb, bool currentOnly,
            AiWeaponProfile requestedWeapon = null, bool hasImmediateAttack = false)
        {
            var choice = new Choice();
            if (!profiles.TryGetValue(unit.PlayerId, out List<AiWeaponProfile> equipment))
            {
                return choice;
            }

            AiTrapRole role = ResolveRole(unit, equipment);
            Vector2Int start = unit.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
            Dictionary<Vector2Int, int> reachable = FindPlacements(board, start, climb,
                currentOnly ? 0 : role == AiTrapRole.Specialist ? 6 : 3);
            UnitStatus status = unit.GetUnitStatus();
            var context = new EvaluationContext
            {
                Unit = unit, Board = board, Start = start, Role = role, Equipment = equipment,
                Forecasts = forecasts, Profiles = profiles, Coverage = coverage,
                Climb = climb, HasImmediateAttack = hasImmediateAttack
            };
            foreach (AiWeaponProfile weapon in equipment)
            {
                if (!weapon.IsUsable || weapon.Data is not TrapperPranamData data ||
                    (requestedWeapon != null && (weapon.IsMain != requestedWeapon.IsMain || weapon.Slot != requestedWeapon.Slot ||
                    !AiId.Equals(weapon.WeaponDefinitionId, requestedWeapon.WeaponDefinitionId))) ||
                    status.CurrentHealth <= data.PranaCost || !status.CanAffordProactiveness(data.ActionPointCost))
                {
                    continue;
                }

                foreach (KeyValuePair<Vector2Int, int> site in reachable)
                {
                    if (!CanReservePlacementResources(status, equipment, data, role, site.Value))
                    {
                        continue;
                    }

                    bool overlaps = HasOverlappingTrap(placements, site.Key, data, board);
                    if (overlaps || (site.Key != start && board.IsOccupied(site.Key, unit)))
                    {
                        continue;
                    }

                    foreach (Forecast forecast in forecasts)
                    {
                        float utility = EvaluateForecast(context, site, weapon, data, forecast);
                        utility += EvaluateTrapChain(placements, site.Key, data, board);
                        if (utility > choice.Utility)
                        {
                            choice.Utility = utility;
                            choice.Coordinate = site.Key;
                            choice.Weapon = weapon;
                            choice.Target = forecast.Enemy;
                        }
                    }
                }
            }

            return choice;
        }

        /// <summary>
        /// 移動、設置、帰路と最小一回の通常攻撃に必要な行動力を確保します。
        /// </summary>
        private static bool CanReservePlacementResources(UnitStatus status, List<AiWeaponProfile> equipment,
            TrapperPranamData data, AiTrapRole role, int steps)
        {
            int movementSteps = steps * (role == AiTrapRole.SniperGuard ? 2 : 1);
            int followUpCost = int.MaxValue;
            foreach (AiWeaponProfile attack in equipment)
            {
                if (attack.IsUsable && attack.UseMode == AiWeaponUseMode.Attack)
                {
                    followUpCost = Mathf.Min(followUpCost, attack.RequiredActionPointCost);
                }
            }

            return status.CanAffordProactiveness(data.ActionPointCost +
                movementSteps * status.MoveProactivenessCost + (followUpCost == int.MaxValue ? 0 : followUpCost));
        }

        /// <summary>
        /// 一体の敵が最初に起動範囲へ入る時点で、設置と追撃の実効価値を求めます。
        /// </summary>
        private static float EvaluateForecast(EvaluationContext context, KeyValuePair<Vector2Int, int> site,
            AiWeaponProfile weapon, TrapperPranamData data, Forecast forecast)
        {
            AiTrapRouteSample sample = FindFirstEntry(context.Board, site.Key, data, forecast);
            if (sample == null)
            {
                return float.NegativeInfinity;
            }

            var key = (forecast.Enemy.PlayerId, sample.Coordinate);
            if (!context.Coverage.TryGetValue(key, out int coveringAllies))
            {
                coveringAllies = CountCoveringAllies(context.Board, sample.Coordinate, forecast.Enemy, context.Profiles);
                context.Coverage[key] = coveringAllies;
            }

            AiTrapKind kind = data is StealthBreakTrapperPranamData ? AiTrapKind.Reveal :
                data is GravityRestraintTrapperPranamData ? AiTrapKind.Restraint : AiTrapKind.Damage;
            float travelSeconds = EstimateTravelSeconds(context.Unit, context.Board, context.Start, site.Value);
            bool immediate = context.HasImmediateAttack || HasAttackInRange(context.Equipment, context.Board,
                context.Start, forecast.Enemy.MapCoordinate);
            float probability = sample.Probability;
            float effectRadius = data is ExplosiveTrapperPranamData explosive ? explosive.Explosion?.Radius ?? 0.0f :
                data is GravityRestraintTrapperPranamData gravity ? gravity.EffectRadius :
                data is StealthBreakTrapperPranamData reveal ? reveal.EffectRadius : 1.0f;
            float mapRadius = effectRadius * ResolveMapScale(site.Key);
            Vector3 activationPosition = context.Board.GetWorldPosition(sample.Coordinate) +
                new Vector3(forecast.Enemy.LastObservedDirection.x, 0.0f, forecast.Enemy.LastObservedDirection.y) *
                forecast.Enemy.ObservedSpeed * data.ActivationDelay;
            if (Vector3.Distance(context.Board.GetWorldPosition(site.Key), activationPosition) > mapRadius)
            {
                probability *= 0.25f;
            }

            UnitStatus status = context.Unit.GetUnitStatus();
            float utility = AiTrapTacticalPolicy.Evaluate(kind, context.Role, probability,
                travelSeconds, sample.ArrivalSeconds, site.Value, coveringAllies,
                sample.GuardsHighGround, CountExits(context.Board, site.Key, context.Climb) <= 2,
                forecast.Enemy.WasStealthObserved, false,
                status.MaxHealth > 0.0f ? (status.CurrentHealth - data.PranaCost) / status.MaxHealth : 0.0f,
                data.RecoveryTime, immediate);
            return utility + (kind == AiTrapKind.Damage
                ? EvaluateDamagePotential(context, forecast, sample, weapon, mapRadius) : 0.0f);
        }

        /// <summary>
        /// 起動範囲に既にいる敵を除外し、予測経路の最初の進入時刻だけを使用します。
        /// </summary>
        private static AiTrapRouteSample FindFirstEntry(AiBoardAdapter board, Vector2Int site,
            TrapperPranamData data, Forecast forecast)
        {
            if (board.GetFloor(site) == board.GetFloor(forecast.Enemy.MapCoordinate) &&
                BoardTrapRegistry.GetHexDistance(site, forecast.Enemy.MapCoordinate) <= data.TriggerRange)
            {
                return null;
            }

            AiTrapRouteSample first = null;
            foreach (AiTrapRouteSample sample in forecast.Route)
            {
                if (board.GetFloor(site) == board.GetFloor(sample.Coordinate) &&
                    BoardTrapRegistry.GetHexDistance(site, sample.Coordinate) <= data.TriggerRange &&
                    (first == null || sample.ArrivalSeconds < first.ArrivalSeconds))
                {
                    first = sample;
                }
            }

            return first;
        }

        /// <summary>
        /// ファレの威力、観測敵の密集と信頼できる撃破機会を加点します。
        /// </summary>
        private static float EvaluateDamagePotential(EvaluationContext context, Forecast forecast,
            AiTrapRouteSample sample, AiWeaponProfile weapon, float radius)
        {
            float utility = Mathf.Min(16.0f, weapon.ExpectedDamage * 0.04f);
            foreach (Forecast other in context.Forecasts)
            {
                if (other != forecast && other.Enemy.ContactState >= AiContactState.MapTracked &&
                    Vector3.Distance(context.Board.GetWorldPosition(sample.Coordinate), other.Enemy.MapWorldPosition) <= radius)
                {
                    utility += 10.0f;
                }
            }

            return utility + (forecast.Enemy.PranaEstimateConfidence > 0.5f &&
                forecast.Enemy.EstimatedPranaRatio < 0.3f ? 18.0f : 0.0f);
        }

        /// <summary>
        /// 装備構成から罠専業・狙撃手の進入路防衛・補助設置を区別します。
        /// </summary>
        private static AiTrapRole ResolveRole(UnitBehavior unit, List<AiWeaponProfile> equipment)
        {
            int attacks = 0;
            int traps = 0;
            bool hasMainTrap = false;
            foreach (AiWeaponProfile weapon in equipment)
            {
                if (weapon == null || !weapon.IsUsable)
                {
                    continue;
                }

                attacks += weapon.UseMode == AiWeaponUseMode.Attack ? 1 : 0;
                traps += weapon.Data is TrapperPranamData ? 1 : 0;
                hasMainTrap |= weapon.IsMain && weapon.Data is TrapperPranamData;
            }

            string roleId = AiRoleResolver.ResolveRoleId(unit);
            return AiTrapTacticalPolicy.ResolveRole(attacks, traps, hasMainTrap,
                AiId.Equals(roleId, AiRoleIds.Sniper),
                AiId.Equals(roleId, AiRoleIds.Supporter));
        }

        /// <summary>
        /// 通行可能な近傍だけを、最短歩数とともに列挙します。
        /// </summary>
        private static Dictionary<Vector2Int, int> FindPlacements(AiBoardAdapter board, Vector2Int start,
            int climb, int maximumSteps)
        {
            var result = new Dictionary<Vector2Int, int> { [start] = 0 };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            while (queue.Count > 0 && result.Count < k_MaximumPlacementCoordinates)
            {
                Vector2Int current = queue.Dequeue();
                if (result[current] >= maximumSteps)
                {
                    continue;
                }

                foreach (Vector2Int neighbor in board.GetNeighbors(current))
                {
                    if (!result.ContainsKey(neighbor) && board.CanStep(current, neighbor, climb))
                    {
                        result.Add(neighbor, result[current] + 1);
                        queue.Enqueue(neighbor);
                        if (result.Count >= k_MaximumPlacementCoordinates)
                        {
                            break;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// 同種罠の重複を抑え、異種罠の連携は隣接セルへの配置を許可します。
        /// </summary>
        private static bool HasOverlappingTrap(IReadOnlyList<BoardTrapMessage> traps, Vector2Int coordinate,
            TrapperPranamData data, AiBoardAdapter board)
        {
            foreach (BoardTrapMessage trap in traps)
            {
                Vector2Int existing = new(trap.X, trap.Y);
                if (existing == coordinate || (trap.PrefabPath == data.PrefabResourcePath &&
                    trap.Floor == board.GetFloor(coordinate) &&
                    BoardTrapRegistry.GetHexDistance(existing, coordinate) <= Mathf.Max(trap.Range, data.TriggerRange)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 起動範囲が隣接する異種の味方罠を評価し、拘束・暴露・爆風を連携させやすくします。
        /// </summary>
        private static float EvaluateTrapChain(IReadOnlyList<BoardTrapMessage> traps, Vector2Int coordinate,
            TrapperPranamData data, AiBoardAdapter board)
        {
            foreach (BoardTrapMessage trap in traps)
            {
                if (trap.PrefabPath != data.PrefabResourcePath && trap.Floor == board.GetFloor(coordinate) &&
                    BoardTrapRegistry.GetHexDistance(new Vector2Int(trap.X, trap.Y), coordinate) <=
                        trap.Range + data.TriggerRange)
                {
                    return 14.0f;
                }
            }

            return 0.0f;
        }

        /// <summary>
        /// 生存味方の実射程と予測地点への射線から追撃できる人数を数えます。
        /// </summary>
        private static int CountCoveringAllies(AiBoardAdapter board, Vector2Int coordinate, AiPublicUnitState enemy,
            Dictionary<int, List<AiWeaponProfile>> profiles)
        {
            int count = 0;
            UnitManager units = UnitManager.Instance;
            foreach (KeyValuePair<int, List<AiWeaponProfile>> pair in profiles)
            {
                if (units == null || !units.TryGetUnit(pair.Key, out UnitBehavior ally) ||
                    ally.GetTacticalMapUnitBehavior() == null)
                {
                    continue;
                }

                Vector2Int origin = ally.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
                if (HasAttackInRange(pair.Value, board, origin, coordinate) &&
                    AiVisibilityEvaluator.CanDirectlySeeFromMapPosition(ally, board.GetWorldPosition(origin),
                        enemy.Unit, board.GetWorldPosition(coordinate)))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// ミクロ盤面のセル間距離と現在速度から、設置役の移動所要時間を見積もります。
        /// </summary>
        private static float EstimateTravelSeconds(UnitBehavior unit, AiBoardAdapter board, Vector2Int origin, int steps)
        {
            if (steps == 0)
            {
                return 0.0f;
            }

            float speed = unit.GetUnitStatus().CurrentMoveSpeed;
            if (speed <= 0.0f)
            {
                return float.PositiveInfinity;
            }

            foreach (Vector2Int neighbor in board.GetNeighbors(origin))
            {
                BoardManager source = BoardManager.Instance;
                float distance = Vector3.Distance(source.GetMicroPhaseHexCellPosition(origin.x, origin.y),
                    source.GetMicroPhaseHexCellPosition(neighbor.x, neighbor.y));
                if (distance > 0.001f)
                {
                    return steps * distance / speed;
                }
            }

            return float.PositiveInfinity;
        }

        /// <summary>
        /// 通常攻撃を現在の距離で使える装備構成か確認します。
        /// </summary>
        private static bool HasAttackInRange(List<AiWeaponProfile> profiles, AiBoardAdapter board,
            Vector2Int origin, Vector2Int target)
        {
            float distance = Vector3.Distance(board.GetWorldPosition(origin), board.GetWorldPosition(target));
            return profiles.Exists(weapon => weapon.IsUsable && weapon.UseMode == AiWeaponUseMode.Attack &&
                distance >= weapon.MinimumRange && distance <= weapon.MaximumRange);
        }

        /// <summary>
        /// 上り可能な通路の出口数を取得します。
        /// </summary>
        private static int CountExits(AiBoardAdapter board, Vector2Int coordinate, int climb)
        {
            int exits = 0;
            foreach (Vector2Int neighbor in board.GetNeighbors(coordinate))
            {
                exits += board.CanStep(coordinate, neighbor, climb) ? 1 : 0;
            }

            return exits;
        }

        /// <summary>
        /// 罠の効果範囲をマップ距離へ変換します。
        /// </summary>
        private static float ResolveMapScale(Vector2Int coordinate)
        {
            BoardManager board = BoardManager.Instance;
            float micro = Mathf.Abs(board.GetMicroPhaseHexCellScale(coordinate.x, coordinate.y).x);
            return micro > 0.0001f ? Mathf.Abs(board.GetMapHexCellScale(coordinate.x, coordinate.y).x) / micro : 1.0f;
        }

        /// <summary>
        /// 通常移動と同じ登坂制限を取得します。
        /// </summary>
        private static int ResolveClimbHeight(UnitBehavior unit = null)
        {
            return unit != null ? unit.MaximumClimbStep
                : Mathf.Max(0, GameDataRepository.Instance?.GetUnitData()?.MaxClimbStep ?? 2);
        }

        /// <summary>
        /// 狙撃手の設置経路を逆に辿り、味方の移動予約を妨げない範囲で元の射撃位置へ戻します。
        /// </summary>
        internal static void AppendReturnPath(AiUnitPlan plan, AiUnitTacticDirective directive,
            AiReservationTable reservations, AiBoardAdapter board, UnitBehavior unit)
        {
            if (!directive.HasTrapReturn || plan.Path.Count == 0 ||
                plan.Path[plan.Path.Count - 1] != directive.TrapCoordinate)
            {
                directive.HasTrapReturn = false;
                return;
            }

            int originalLength = plan.Path.Count;
            for (int index = originalLength - 2; index >= 0; index--)
            {
                Vector2Int from = plan.Path[plan.Path.Count - 1];
                Vector2Int to = plan.Path[index];
                if (!board.CanStep(from, to, ResolveClimbHeight(unit)) || board.IsOccupied(to, unit) ||
                    reservations.IsMoveReserved(plan.Path.Count, from, to, unit.PlayerId))
                {
                    break;
                }

                plan.Path.Add(to);
            }

            directive.TrapReturnCoordinate = plan.Path[plan.Path.Count - 1];
        }

        /// <summary>
        /// 罠の通路付近にいる観測敵へ味方の追撃を合わせ、既存の退避と設置指示は維持します。
        /// </summary>
        private static void AssignFollowUp(AiTeamTacticContext context, AiTeamTacticPlan plan,
            IReadOnlyList<BoardTrapMessage> placements)
        {
            foreach (SoloAiAgent agent in context.Agents)
            {
                AiUnitTacticDirective directive = plan.GetDirective(agent.Unit.PlayerId);
                if (directive == null || directive.HasTrapPlacement || directive.SuppressWeaponUse || directive.ForceReposition)
                {
                    continue;
                }

                AiPublicUnitState bestTarget = null;
                float bestDistance = float.MaxValue;
                foreach (AiPublicUnitState enemy in context.Snapshot.Enemies)
                {
                    if (enemy == null || !enemy.IsAlive || enemy.ContactState < AiContactState.MapTracked)
                    {
                        continue;
                    }

                    foreach (BoardTrapMessage trap in placements)
                    {
                        if (BoardTrapRegistry.IsInTriggerRange(trap, enemy.MapCoordinate, context.Board.GetFloor(enemy.MapCoordinate)))
                        {
                            AiPublicUnitState self = context.FindAlly(agent.Unit.PlayerId);
                            float distance = context.Board.EstimateCellDistance(self.MapCoordinate, enemy.MapCoordinate);
                            if (distance < bestDistance)
                            {
                                bestTarget = enemy;
                                bestDistance = distance;
                            }
                            break;
                        }
                    }
                }

                if (bestTarget != null)
                {
                    directive.Target = bestTarget.Unit;
                    directive.HasTargetCoordinate = true;
                    directive.TargetCoordinate = bestTarget.MapCoordinate;
                    directive.UseCombatRange = true;
                    directive.TaskId = AiTeamTaskIds.TrapFollowUp;
                }
            }
        }

        /// <summary>
        /// 設置予定の通路を射程に収める味方を一人ずつ選び、発動前から待ち伏せを準備します。
        /// </summary>
        private static void AssignPlannedSupport(AiTeamTacticContext context, AiTeamTacticPlan plan,
            Dictionary<int, List<AiWeaponProfile>> profiles)
        {
            var assigned = new HashSet<int>();
            foreach (AiUnitTacticDirective placement in plan.Directives.Values)
            {
                if (!placement.HasTrapPlacement)
                {
                    continue;
                }

                AiUnitTacticDirective best = null;
                float nearest = 8.0f;
                foreach (SoloAiAgent agent in context.Agents)
                {
                    AiUnitTacticDirective support = plan.GetDirective(agent.Unit.PlayerId);
                    if (support == null || support.HasTrapPlacement || support.SuppressWeaponUse ||
                        support.ForceReposition || assigned.Contains(agent.Unit.PlayerId) ||
                        !profiles.TryGetValue(agent.Unit.PlayerId, out List<AiWeaponProfile> equipment) ||
                        !equipment.Exists(weapon => weapon.IsUsable && weapon.UseMode == AiWeaponUseMode.Attack))
                    {
                        continue;
                    }

                    float distance = context.Board.EstimateCellDistance(
                        context.FindAlly(agent.Unit.PlayerId).MapCoordinate, placement.TrapCoordinate);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        best = support;
                    }
                }

                if (best != null)
                {
                    assigned.Add(best.PlayerId);
                    best.Target = placement.Target;
                    best.HasTargetCoordinate = true;
                    best.TargetCoordinate = placement.TrapCoordinate;
                    best.UseCombatRange = true;
                    best.TaskId = AiTeamTaskIds.TrapFollowUp;
                    best.FormationWeightMultiplier = 0.35f;
                }
            }
        }
    }
}
