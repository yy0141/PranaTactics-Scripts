using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.Unit;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// AP内で到達可能なヘックスを探索し、
    /// Unitロール・危険度・高低差・味方予約をまとめて評価します。
    /// </summary>
    public sealed class AiMacroPlanner
    {
        private const int k_BasePlanningSteps = 18;
        /// <summary>
        /// 交戦経路と予備区間を合わせて確保する移動マス数です。
        /// </summary>
        private const int k_MinimumPlannedSteps = 20;

        /// <summary>
        /// 予備区間の候補を確定する際の探索ノード上限です。
        /// </summary>
        private const int k_ReserveSearchNodes = 256;

        private const int k_MaximumPlanningSteps = 60;
        internal const int k_ReservedRepositionSteps = 2;
        private const float k_RevisitPenalty = 12.0f;
        private const float k_TravelRewardDistance = 24.0f;
        private const float k_SniperStopUtility = 80.0f;

        private struct SearchKey : IEquatable<SearchKey>
        {
            public Vector2Int Coordinate;

            public int Step;

            public int ClimbPrana;
            public int SniperStopCount;

            public bool Equals(SearchKey other)
            {
                return Coordinate == other.Coordinate && Step == other.Step && ClimbPrana == other.ClimbPrana &&
                    SniperStopCount == other.SniperStopCount;
            }

            public override bool Equals(object obj)
            {
                return obj is SearchKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (((Coordinate.GetHashCode() * 397) ^ Step) * 397 ^ ClimbPrana) * 397 ^ SniperStopCount;
                }
            }
        }

        private struct OpenNode
        {
            public SearchKey Key;

            public float Cost;
            public int RevisitCount;
            public Vector2Int FirstSniperStop;
            public Vector2Int SecondSniperStop;
        }

        private sealed class MinHeap
        {
            private readonly List<OpenNode> _items = new List<OpenNode>();

            public int Count => _items.Count;

            public void Push(OpenNode node)
            {
                _items.Add(node);
                int index = _items.Count - 1;

                while (index > 0)
                {
                    int parent = (index - 1) / 2;

                    if (_items[parent].Cost <= node.Cost)
                    {
                        break;
                    }

                    _items[index] = _items[parent];
                    index = parent;
                }

                _items[index] = node;
            }

            public OpenNode Pop()
            {
                OpenNode result = _items[0];
                OpenNode last = _items[_items.Count - 1];

                _items.RemoveAt(_items.Count - 1);

                if (_items.Count == 0)
                {
                    return result;
                }

                int index = 0;

                while (true)
                {
                    int left = index * 2 + 1;
                    int right = left + 1;

                    if (left >= _items.Count)
                    {
                        break;
                    }

                    int smallest = right < _items.Count && _items[right].Cost < _items[left].Cost ? right : left;

                    if (_items[smallest].Cost >= last.Cost)
                    {
                        break;
                    }

                    _items[index] = _items[smallest];
                    index = smallest;
                }

                _items[index] = last;

                return result;
            }
        }

        /// <summary>
        /// 直接視認必須武器について、各候補Hexから対象へ射線が通るかを
        /// 1座標につき1回だけ評価します。
        /// </summary>
        private sealed class DirectFirePositionEvaluator
        {
            private const float k_ClearLineUtility = 85.0f;

            private const float k_BlockedLinePenalty = 55.0f;

            private readonly AiBoardAdapter _board;

            private readonly UnitBehavior _self;

            private readonly UnitBehavior _target;

            private readonly Vector2Int _targetCoordinate;

            private readonly AiWeaponProfile _weapon;

            private readonly Dictionary<Vector2Int, float> _utilityCache = new Dictionary<Vector2Int, float>();

            private readonly bool _isEnabled;
            private readonly int _sniperTravelSteps;
            private readonly float _sniperMoveCost;
            private readonly Vector2Int _start;

            public DirectFirePositionEvaluator(
                AiBoardAdapter board,
                UnitBehavior self,
                UnitBehavior target,
                Vector2Int targetCoordinate,
                AiWeaponProfile weapon,
                Vector2Int start,
                AiUnitTacticDirective directive)
            {
                _board = board;
                _self = self;
                _target = target;
                _targetCoordinate = targetCoordinate;
                _weapon = weapon;
                _start = start;
                _isEnabled = _board != null && _self != null && _target != null && _weapon != null &&
                    _weapon.IsUsable &&
                    _weapon.UseMode == AiWeaponUseMode.Attack &&
                    _weapon.VisibilityRequirement == AiVisibilityRequirement.DirectVisible;
                if (_isEnabled && weapon.WeaponRole == AiUnitRole.Sniper &&
                    (directive == null || (directive.UseCombatRange && !directive.SuppressWeaponUse &&
                        !directive.HasTrapPlacement)))
                {
                    float phaseSeconds = GameDataRepository.Instance?.GetGameData()?.MicroPhaseDuration ?? 30.0f;
                    float travelSeconds = Mathf.Max(0.0f, phaseSeconds - 10.0f);
                    UnitStatus status = self.GetUnitStatus();
                    _sniperMoveCost = ReadMoveCost(status);
                    _sniperTravelSteps = Mathf.FloorToInt(status.MoveSpeed * travelSeconds /
                        Mathf.Max(0.1f, board.GetCellSpacing(start)));
                }
            }

            /// <summary>
            /// 経路に、同じターン中に使える二つまでの狙撃位置を記録します。
            /// </summary>
            internal void TrackSniperStop(ref OpenNode next)
            {
                if (_sniperTravelSteps < 2 || next.Key.SniperStopCount >= 2 || next.Key.Step > _sniperTravelSteps ||
                    next.Key.Coordinate == _start)
                {
                    return;
                }

                float neededActionPoints = next.Key.Step * _sniperMoveCost +
                    (next.Key.SniperStopCount + 1) * _weapon.ActionPointCost;
                if (neededActionPoints > _self.GetUnitStatus().ActionPoint)
                {
                    return;
                }

                if (next.Key.SniperStopCount == 0 && next.Key.Step > Math.Max(1, _sniperTravelSteps / 2))
                {
                    return;
                }

                if (next.Key.SniperStopCount == 1 && _board.EstimateCellDistance(next.FirstSniperStop, next.Key.Coordinate) <
                    AiCombatDecisionPolicy.k_SniperRelocationDistance)
                {
                    return;
                }

                if (Evaluate(next.Key.Coordinate) <= 0.0f)
                {
                    return;
                }

                if (next.Key.SniperStopCount == 0)
                {
                    next.FirstSniperStop = next.Key.Coordinate;
                }
                else
                {
                    next.SecondSniperStop = next.Key.Coordinate;
                }

                next.Key.SniperStopCount++;
            }

            public float Evaluate(Vector2Int coordinate)
            {
                if (!_isEnabled)
                {
                    return 0.0f;
                }

                if (_utilityCache.TryGetValue(coordinate, out float cachedUtility))
                {
                    return cachedUtility;
                }

                Vector3 selfPosition = _board.GetWorldPosition(coordinate);
                Vector3 targetPosition = _board.GetWorldPosition(_targetCoordinate);
                Vector2 selfPosition2D = new Vector2(selfPosition.x, selfPosition.z);
                Vector2 targetPosition2D = new Vector2(targetPosition.x, targetPosition.z);
                float distance = Vector2.Distance(selfPosition2D, targetPosition2D);

                if (distance < _weapon.MinimumRange || distance > _weapon.MaximumRange)
                {
                    _utilityCache[coordinate] = 0.0f;

                    return 0.0f;
                }

                bool hasClearLine = AiVisibilityEvaluator.HasClearFireLane(
                    _self, _target, _weapon, coordinate, _targetCoordinate);
                float utility = hasClearLine ? k_ClearLineUtility : -k_BlockedLinePenalty;

                _utilityCache[coordinate] = utility;

                return utility;
            }
        }

        private readonly AiBoardAdapter _board;

        private readonly AiDifficultyProfile _difficulty;

        public AiMacroPlanner(AiBoardAdapter board, AiDifficultyProfile difficulty = null)
        {
            _board = board;
            _difficulty = difficulty ?? AiDifficultyProfile.Create(AiDifficulty.Normal);
        }

        public AiUnitPlan Plan(
            UnitBehavior self,
            UnitBehavior target,
            IReadOnlyList<AiPublicUnitState> enemies,
            IReadOnlyList<AiPublicUnitState> allies,
            AiReservationTable reservations,
            int planGenerationId = 0,
            AiUnitTacticDirective directive = null)
        {
            AiUnitPlan result = new AiUnitPlan
            {
                Target = directive != null && directive.Target != null ? directive.Target : target,
                PlanGenerationId = planGenerationId,
                TeamTaskId = directive != null ? directive.TaskId : AiTeamTaskIds.EngagePrimary
            };

            if (self == null || self.GetTacticalMapUnitBehavior() == null)
            {
                return result;
            }

            Vector2Int start = self.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
            Vector2Int targetCoordinate;

            if (!TryResolvePlanningCoordinate(target, directive, out targetCoordinate))
            {
                result.Path.Add(start);
                AppendReserveRoute(result, self, reservations, new AiDangerEvaluator(_board, enemies, self, _difficulty));
                return result;
            }

            int maximumClimbHeight = ResolveMaximumClimbHeight(self);
            string roleId = AiRoleResolver.ResolveRoleId(self);
            AiRoleProfile profile = BuildMovementProfile(
                self,
                start,
                targetCoordinate,
                roleId,
                result,
                out AiWeaponProfile plannedWeapon);
            DirectFirePositionEvaluator directFireEvaluator = new DirectFirePositionEvaluator(
                _board,
                self,
                result.Target,
                targetCoordinate,
                plannedWeapon,
                start,
                directive);
            int maximumSteps = ResolveMaximumSteps(self, profile, plannedWeapon, directive);
            float minimumDisplacement = ResolveMinimumPlannedDisplacement(maximumSteps, directive);
            AiDangerEvaluator dangerEvaluator = new AiDangerEvaluator(_board, enemies, self, _difficulty);
            AiTeamEvaluator teamEvaluator = new AiTeamEvaluator(_board, allies);
            var positionUtilities = new Dictionary<Vector2Int, float>();
            float startDanger = dangerEvaluator.Evaluate(start);
            MinHeap open = new MinHeap();
            Dictionary<SearchKey, float> bestCosts = new Dictionary<SearchKey, float>();
            Dictionary<SearchKey, SearchKey> parents = new Dictionary<SearchKey, SearchKey>();
            SearchKey startKey = new SearchKey
            {
                Coordinate = start,
                Step = 0
            };

            bestCosts[startKey] = 0f;
            open.Push(new OpenNode { Key = startKey, Cost = 0f });
            OpenNode fallbackBestNode = new OpenNode { Key = startKey };
            float fallbackBestUtility = EvaluateDestination(
                start,
                0,
                start,
                targetCoordinate,
                profile,
                dangerEvaluator,
                teamEvaluator,
                self,
                roleId,
                directive,
                startDanger,
                directFireEvaluator,
                positionUtilities);
            OpenNode preferredBestNode = fallbackBestNode;
            float preferredBestUtility = float.NegativeInfinity;
            bool hasPreferredCandidate = minimumDisplacement <= 0;

            if (hasPreferredCandidate)
            {
                preferredBestUtility = fallbackBestUtility;
            }

            while (open.Count > 0)
            {
                OpenNode current = open.Pop();

                if (!bestCosts.TryGetValue(current.Key, out float storedCost) ||
                    current.Cost > storedCost +
                    0.001f)
                {
                    continue;
                }

                float utility = EvaluateDestination(
                    current.Key.Coordinate,
                    current.Key.Step,
                    start,
                    targetCoordinate,
                    profile,
                    dangerEvaluator,
                    teamEvaluator,
                    self,
                    roleId,
                    directive,
                    startDanger,
                    directFireEvaluator,
                    positionUtilities) - current.Key.ClimbPrana * 0.25f - current.RevisitCount * k_RevisitPenalty +
                    current.Key.SniperStopCount * k_SniperStopUtility;

                if (utility > fallbackBestUtility)
                {
                    fallbackBestUtility = utility;
                    fallbackBestNode = current;
                }

                if (utility > preferredBestUtility && (minimumDisplacement <= 0 ||
                    _board.EstimateCellDistance(start, current.Key.Coordinate) >= minimumDisplacement))
                {
                    preferredBestUtility = utility;
                    preferredBestNode = current;
                    hasPreferredCandidate = true;
                }

                if (current.Key.Step >= maximumSteps)
                {
                    continue;
                }

                foreach (Vector2Int neighbor in _board.GetNeighbors(current.Key.Coordinate))
                {
                    int nextStep = current.Key.Step + 1;

                    bool isRevisit = RouteContains(current.Key, neighbor, parents);

                    if (!_board.CanStep(current.Key.Coordinate, neighbor, maximumClimbHeight) ||
                        !TryReserveClimbPrana(self, current.Key, neighbor, out int climbPrana))
                    {
                        continue;
                    }

                    if (_board.IsOccupied(neighbor, self))
                    {
                        continue;
                    }

                    if (reservations != null &&
                        reservations.IsMoveReserved(
                        nextStep,
                        current.Key.Coordinate,
                        neighbor,
                        self.PlayerId))
                    {
                        continue;
                    }

                    float danger = dangerEvaluator.Evaluate(neighbor);
                    float movementCost = 1f + danger * 0.025f * profile.DangerWeight;
                    float nextCost = current.Cost + movementCost + (isRevisit ? k_RevisitPenalty : 0.0f);
                    OpenNode next = CreateNeighborNode(current, neighbor, nextStep, climbPrana, nextCost, isRevisit);
                    directFireEvaluator.TrackSniperStop(ref next);
                    SearchKey nextKey = next.Key;

                    if (bestCosts.TryGetValue(nextKey, out float oldCost) && oldCost <= nextCost)
                    {
                        continue;
                    }

                    bestCosts[nextKey] = nextCost;
                    parents[nextKey] = current.Key;
                    open.Push(next);
                }
            }

            OpenNode selectedBestNode = hasPreferredCandidate ? preferredBestNode : fallbackBestNode;
            float selectedBestUtility = hasPreferredCandidate ? preferredBestUtility : fallbackBestUtility;

            CompleteRoute(result, startKey, selectedBestNode, parents);
            if (directive?.HasTrapPlacement != true)
            {
                AppendReserveRoute(result, self, reservations, dangerEvaluator);
            }

            result.Utility = selectedBestUtility;
            result.EvaluatedCoordinates = positionUtilities.Count;

            return result;
        }

        /// <summary>
        /// Macro Phaseの経路探索を複数フレームに分割して実行します。
        /// </summary>
        /// <param name="self">
        /// 経路を探索するAIユニットです。
        /// </param>
        /// <param name="target">
        /// 攻撃対象のユニットです。
        /// </param>
        /// <param name="enemies">
        /// 敵ユニット一覧です。
        /// </param>
        /// <param name="reservations">
        /// 味方AIの移動予約です。
        /// </param>
        /// <param name="onCompleted">
        /// 探索完了時に呼び出すコールバックです。
        /// </param>
        /// <param name="nodesPerFrame">
        /// 1フレームで処理する最大ノード数です。
        /// </param>
        /// <param name="timeBudgetMilliseconds">
        /// 1フレームで探索に使用する目安時間です。
        /// </param>
        /// <param name="shouldFinish">
        /// trueの場合、探索済みの最善経路を確定します。
        /// フレームをまたぐ待ち時間も含めた期限管理に使用します。
        /// </param>
        /// <remarks>
        /// <para>フェーズ終了でコルーチンが破棄される前に部分解を返します。</para>
        /// </remarks>
        public IEnumerator PlanIncremental(
            UnitBehavior self,
            UnitBehavior target,
            IReadOnlyList<AiPublicUnitState> enemies,
            IReadOnlyList<AiPublicUnitState> allies,
            AiReservationTable reservations,
            Action<AiUnitPlan> onCompleted,
            int nodesPerFrame = 256,
            float timeBudgetMilliseconds = 3.0f,
            int planGenerationId = 0,
            AiUnitTacticDirective directive = null,
            Func<bool> shouldFinish = null)
        {
            AiUnitPlan result = new AiUnitPlan
            {
                Target = directive != null && directive.Target != null ? directive.Target : target,
                PlanGenerationId = planGenerationId,
                TeamTaskId = directive != null ? directive.TaskId : AiTeamTaskIds.EngagePrimary
            };

            if (self == null || self.GetTacticalMapUnitBehavior() == null)
            {
                onCompleted?.Invoke(result);
                yield break;
            }

            Vector2Int start = self.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
            Vector2Int targetCoordinate;

            if (!TryResolvePlanningCoordinate(target, directive, out targetCoordinate))
            {
                result.Path.Add(start);
                AppendReserveRoute(result, self, reservations, new AiDangerEvaluator(_board, enemies, self, _difficulty));
                onCompleted?.Invoke(result);
                yield break;
            }

            int maximumClimbHeight = ResolveMaximumClimbHeight(self);
            string roleId = AiRoleResolver.ResolveRoleId(self);
            AiRoleProfile profile = BuildMovementProfile(
                self,
                start,
                targetCoordinate,
                roleId,
                result,
                out AiWeaponProfile plannedWeapon);
            DirectFirePositionEvaluator directFireEvaluator = new DirectFirePositionEvaluator(
                _board,
                self,
                result.Target,
                targetCoordinate,
                plannedWeapon,
                start,
                directive);
            int maximumSteps = ResolveMaximumSteps(self, profile, plannedWeapon, directive);
            float minimumDisplacement = ResolveMinimumPlannedDisplacement(maximumSteps, directive);
            AiDangerEvaluator dangerEvaluator = new AiDangerEvaluator(_board, enemies, self, _difficulty);
            AiTeamEvaluator teamEvaluator = new AiTeamEvaluator(_board, allies);
            var positionUtilities = new Dictionary<Vector2Int, float>();
            float startDanger = dangerEvaluator.Evaluate(start);
            MinHeap open = new MinHeap();
            Dictionary<SearchKey, float> bestCosts = new Dictionary<SearchKey, float>();
            Dictionary<SearchKey, SearchKey> parents = new Dictionary<SearchKey, SearchKey>();
            SearchKey startKey = new SearchKey
            {
                Coordinate = start,
                Step = 0
            };

            bestCosts[startKey] = 0.0f;
            open.Push(new OpenNode { Key = startKey, Cost = 0.0f });
            OpenNode fallbackBestNode = new OpenNode { Key = startKey };
            float fallbackBestUtility = EvaluateDestination(
                start,
                0,
                start,
                targetCoordinate,
                profile,
                dangerEvaluator,
                teamEvaluator,
                self,
                roleId,
                directive,
                startDanger,
                directFireEvaluator,
                positionUtilities);
            OpenNode preferredBestNode = fallbackBestNode;
            float preferredBestUtility = float.NegativeInfinity;
            bool hasPreferredCandidate = minimumDisplacement <= 0;

            if (hasPreferredCandidate)
            {
                preferredBestUtility = fallbackBestUtility;
            }

            int safeNodesPerFrame = Mathf.Max(1, nodesPerFrame);
            float safeTimeBudgetSeconds = Mathf.Max(0.0001f, timeBudgetMilliseconds * 0.001f);
            int processedNodes = 0;
            float frameStartTime = Time.realtimeSinceStartup;

            while (open.Count > 0)
            {
                if (shouldFinish != null && shouldFinish())
                {
                    result.WasPlanningTimeLimited = true;
                    break;
                }

                OpenNode current = open.Pop();

                processedNodes++;
                bool isCurrentNodeValid = bestCosts.TryGetValue(current.Key, out float storedCost) &&
                    current.Cost <= storedCost +
                    0.001f;

                if (isCurrentNodeValid)
                {
                    result.EvaluatedNodes++;
                    float utility = EvaluateDestination(
                        current.Key.Coordinate,
                        current.Key.Step,
                        start,
                        targetCoordinate,
                        profile,
                        dangerEvaluator,
                        teamEvaluator,
                        self,
                        roleId,
                        directive,
                        startDanger,
                        directFireEvaluator,
                        positionUtilities) - current.Key.ClimbPrana * 0.25f - current.RevisitCount * k_RevisitPenalty +
                        current.Key.SniperStopCount * k_SniperStopUtility;

                    if (utility > fallbackBestUtility)
                    {
                        fallbackBestUtility = utility;
                        fallbackBestNode = current;
                    }

                    if (utility > preferredBestUtility && (minimumDisplacement <= 0 ||
                        _board.EstimateCellDistance(start, current.Key.Coordinate) >= minimumDisplacement))
                    {
                        preferredBestUtility = utility;
                        preferredBestNode = current;
                        hasPreferredCandidate = true;
                    }

                    if (current.Key.Step < maximumSteps)
                    {
                        foreach (Vector2Int neighbor in _board.GetNeighbors(current.Key.Coordinate))
                        {
                            int nextStep = current.Key.Step + 1;

                            bool isRevisit = RouteContains(current.Key, neighbor, parents);

                            if (!_board.CanStep(current.Key.Coordinate, neighbor, maximumClimbHeight) ||
                                !TryReserveClimbPrana(self, current.Key, neighbor, out int climbPrana))
                            {
                                continue;
                            }

                            if (_board.IsOccupied(neighbor, self))
                            {
                                continue;
                            }

                            if (reservations != null &&
                                reservations.IsMoveReserved(
                                nextStep,
                                current.Key.Coordinate,
                                neighbor,
                                self.PlayerId))
                            {
                                continue;
                            }

                            float danger = dangerEvaluator.Evaluate(neighbor);
                            float movementCost = 1.0f + danger * 0.025f * profile.DangerWeight;
                            float nextCost = current.Cost + movementCost + (isRevisit ? k_RevisitPenalty : 0.0f);
                            OpenNode next = CreateNeighborNode(current, neighbor, nextStep, climbPrana, nextCost, isRevisit);
                            directFireEvaluator.TrackSniperStop(ref next);
                            SearchKey nextKey = next.Key;

                            if (bestCosts.TryGetValue(nextKey, out float oldCost) && oldCost <= nextCost)
                            {
                                continue;
                            }

                            bestCosts[nextKey] = nextCost;
                            parents[nextKey] = current.Key;
                            open.Push(next);
                        }
                    }
                }

                float elapsed = Time.realtimeSinceStartup - frameStartTime;

                if (open.Count > 0 &&
                    (processedNodes >= safeNodesPerFrame || elapsed >= safeTimeBudgetSeconds))
                {
                    processedNodes = 0;
                    yield return null;
                    frameStartTime = Time.realtimeSinceStartup;
                }
            }

            OpenNode selectedBestNode = hasPreferredCandidate ? preferredBestNode : fallbackBestNode;
            float selectedBestUtility = hasPreferredCandidate ? preferredBestUtility : fallbackBestUtility;

            CompleteRoute(result, startKey, selectedBestNode, parents);
            if (directive?.HasTrapPlacement != true)
            {
                AppendReserveRoute(result, self, reservations, dangerEvaluator);
            }

            result.Utility = selectedBestUtility;
            result.EvaluatedCoordinates = positionUtilities.Count;
            onCompleted?.Invoke(result);
        }

        /// <summary>
        /// Unitロールと装備武器の射程を統合した
        /// Macro移動用プロファイルを構築します。
        /// </summary>
        private AiRoleProfile BuildMovementProfile(
            UnitBehavior self,
            Vector2Int start,
            Vector2Int targetCoordinate,
            string roleId,
            AiUnitPlan result,
            out AiWeaponProfile plannedWeapon)
        {
            float cellSpacing = _board.GetCellSpacing(start);
            AiWeaponSelector weaponSelector = new AiWeaponSelector();
            AiRoleProfile profile = weaponSelector.BuildMovementProfile(
                self,
                roleId,
                cellSpacing,
                out plannedWeapon,
                _board.EstimateCellDistance(start, targetCoordinate) * cellSpacing,
                preferSniper: true);

            if (result != null)
            {
                result.PreferredMinimumCells = profile.PreferredMinimumCells;
                result.PreferredMaximumCells = profile.PreferredMaximumCells;
                result.PlannedWeaponRole = plannedWeapon != null ? plannedWeapon.WeaponRole : AiDefinitionRegistry.GetRole(
                    roleId).LegacyRole;
                result.PlannedWeaponRoleId = plannedWeapon != null ? plannedWeapon.WeaponRoleId : roleId;
                result.PlannedWeaponName = plannedWeapon != null ? plannedWeapon.DisplayName : string.Empty;
                result.SniperActionPointCost = plannedWeapon?.WeaponRole == AiUnitRole.Sniper
                    ? plannedWeapon.ActionPointCost : 0;
            }

            return profile;
        }

        /// <summary>
        /// 座標の評価を再利用し、ステップ数ごとの移動・再配置ペナルティを反映します。
        /// </summary>
        /// <remarks>
        /// <para>直接視認評価は戦闘距離の周辺だけで実行します。</para>
        /// <para>座標ごとのキャッシュと合わせ、6対6でも全探索ノードに</para>
        /// <para>Physics判定を行わないようにします。</para>
        /// </remarks>
        private float EvaluateDestination(
            Vector2Int coordinate,
            int steps,
            Vector2Int start,
            Vector2Int target,
            AiRoleProfile profile,
            AiDangerEvaluator dangerEvaluator,
            AiTeamEvaluator teamEvaluator,
            UnitBehavior self,
            string roleId,
            AiUnitTacticDirective directive,
            float startDanger,
            DirectFirePositionEvaluator directFireEvaluator,
            Dictionary<Vector2Int, float> positionUtilities)
        {
            if (!positionUtilities.TryGetValue(coordinate, out float utility))
            {
                utility = EvaluatePosition(coordinate, start, target, profile,
                    dangerEvaluator, teamEvaluator, self, roleId, directive,
                    startDanger, directFireEvaluator);
                positionUtilities[coordinate] = utility;
            }

            float repositionPenalty = directive != null && directive.ForceReposition
                ? Mathf.Max(0, Mathf.Max(1, directive.MinimumRepositionSteps) - steps) *
                    Mathf.Max(1.0f, directive.RepositionWeight)
                : 0.0f;
            return utility - steps * Mathf.Max(1.0f, profile.MovementWeight) - repositionPenalty;
        }

        /// <summary>
        /// 移動ステップ数に依存しない座標の価値を評価します。
        /// </summary>
        /// <remarks>
        /// 危険度、射線と味方配置は1体の計画中のSnapshotに対して評価し、
        /// 同じ座標の別ステップでは再計算しません。
        /// </remarks>
        private float EvaluatePosition(
            Vector2Int coordinate,
            Vector2Int start,
            Vector2Int target,
            AiRoleProfile profile,
            AiDangerEvaluator dangerEvaluator,
            AiTeamEvaluator teamEvaluator,
            UnitBehavior self,
            string roleId,
            AiUnitTacticDirective directive,
            float startDanger,
            DirectFirePositionEvaluator directFireEvaluator)
        {
            float distanceToTarget = _board.EstimateCellDistance(coordinate, target);
            bool useCombatRange = directive == null || directive.UseCombatRange;
            float rangeUtility;

            if (!useCombatRange)
            {
                float referenceWeight = directive != null ? Mathf.Max(0.0f, directive.ReferenceDistanceWeight) : 10.0f;

                rangeUtility = 42.0f - distanceToTarget * referenceWeight;
            }
            else if (distanceToTarget < profile.PreferredMinimumCells)
            {
                rangeUtility = -(profile.PreferredMinimumCells - distanceToTarget) * 18f;
            }
            else if (distanceToTarget > profile.PreferredMaximumCells)
            {
                rangeUtility = -(distanceToTarget - profile.PreferredMaximumCells) * 13f;
            }
            else
            {
                float middle = (profile.PreferredMinimumCells + profile.PreferredMaximumCells) * 0.5f;

                rangeUtility = 38f - Mathf.Abs(distanceToTarget - middle) * 3f;
            }

            float danger = dangerEvaluator.Evaluate(coordinate);
            int startFloor = _board.GetFloor(start);
            int destinationFloor = _board.GetFloor(coordinate);
            float highGroundUtility = (destinationFloor - startFloor) * profile.HighGroundWeight * (directive != null ? Mathf.Max(
                0.0f,
                directive.HighGroundWeightMultiplier) : 1.0f);
            float formationUtility = teamEvaluator != null ? teamEvaluator.Evaluate(coordinate, self, roleId) : 0.0f;
            float formationMultiplier = directive != null ? Mathf.Max(
                0.0f,
                directive.FormationWeightMultiplier) : 1.0f;

            formationUtility *= formationMultiplier;

            if (teamEvaluator != null && directive != null && directive.RequireMutualCoverage)
            {
                formationUtility += teamEvaluator.EvaluateMutualCoverage(
                    coordinate,
                    self,
                    directive.CoverageMinimumCells,
                    directive.CoverageMaximumCells) * formationMultiplier;
            }

            float dangerMultiplier = directive != null ? Mathf.Max(0.0f, directive.DangerWeightMultiplier) : 1.0f;
            float repositionUtility = EvaluateRepositionUtility(
                coordinate,
                start,
                target,
                danger,
                startDanger,
                directive);
            bool isNearCombatBand = distanceToTarget >= Mathf.Max(0.0f, profile.PreferredMinimumCells - 2.0f) &&
                distanceToTarget <= profile.PreferredMaximumCells +
                2.0f;
            float directFirePositionUtility = useCombatRange && isNearCombatBand &&
                directFireEvaluator != null ? directFireEvaluator.Evaluate(
                coordinate) : 0.0f;
            dangerMultiplier = AiCombatDecisionPolicy.ResolveEngagementDangerMultiplier(
                dangerMultiplier,
                directFirePositionUtility > 0.0f,
                directive != null && directive.ForceReposition);

            float trapPlacementUtility = directive != null && directive.HasTrapPlacement &&
                coordinate == directive.TrapCoordinate ? 90.0f : 0.0f;
            float travelReward = useCombatRange && directive?.HasTrapPlacement != true
                ? Mathf.Min(_board.EstimateCellDistance(start, coordinate), k_TravelRewardDistance) * 8.0f
                : 0.0f;
            float sniperPositionPenalty = useCombatRange &&
                self.SniperShotCount >= AiCombatDecisionPolicy.k_SniperShotsBeforeRelocation &&
                self.SniperFiringCell is Vector2Int firingCell
                ? Mathf.Max(0.0f, AiCombatDecisionPolicy.k_SniperRelocationDistance -
                    _board.EstimateCellDistance(firingCell, coordinate)) * 18.0f
                : 0.0f;
            bool canPursueAltitude = directive == null || (!directive.HasTrapPlacement && !directive.SuppressWeaponUse &&
                (!directive.HasTargetCoordinate || directive.UseCombatRange));
            bool withinAltitudeApproach = distanceToTarget <= profile.PreferredMaximumCells + 3.0f;
            float altitudeUtility = canPursueAltitude && withinAltitudeApproach
                ? AiOptionTacticsPolicy.EvaluateAltitudePosition(self.NormalMaximumClimbStep, self.MaximumClimbStep,
                    startFloor, destinationFloor, _board.GetFloor(target), isNearCombatBand, danger) : 0.0f;
            return trapPlacementUtility + rangeUtility + highGroundUtility + altitudeUtility + formationUtility + repositionUtility +
                directFirePositionUtility + travelReward - sniperPositionPenalty - danger * profile.DangerWeight * dangerMultiplier;
        }

        /// <summary>
        /// 攻撃不能または危険な現在位置に留まることを避け、
        /// 射線を作り直せる実移動量と安全性を評価します。
        /// </summary>
        private float EvaluateRepositionUtility(
            Vector2Int coordinate,
            Vector2Int start,
            Vector2Int target,
            float danger,
            float startDanger,
            AiUnitTacticDirective directive)
        {
            if (directive == null || !directive.ForceReposition)
            {
                return 0.0f;
            }

            int minimumSteps = Mathf.Max(1, directive.MinimumRepositionSteps);
            float repositionWeight = Mathf.Max(1.0f, directive.RepositionWeight);
            float displacement = _board.EstimateCellDistance(start, coordinate);
            float minimumDisplacement = Mathf.Max(1.0f, minimumSteps * 0.5f);
            float utility = 0.0f;

            if (displacement < minimumDisplacement)
            {
                utility -= (minimumDisplacement - displacement) * repositionWeight * 1.5f;
            }
            else
            {
                utility += Mathf.Min(displacement, minimumDisplacement + 3.0f) * repositionWeight * 0.45f;
            }

            utility += (startDanger - danger) * Mathf.Max(0.0f, directive.DangerEscapeWeight);

            if (directive.PreferLateralReposition)
            {
                Vector2 startDirection = new Vector2(start.x - target.x, start.y - target.y);
                Vector2 destinationDirection = new Vector2(coordinate.x - target.x, coordinate.y - target.y);

                if (startDirection.sqrMagnitude > 0.001f && destinationDirection.sqrMagnitude > 0.001f)
                {
                    float directionChange = 1.0f - Mathf.Clamp(
                        Vector2.Dot(
                        startDirection.normalized,
                        destinationDirection.normalized),
                        -1.0f,
                        1.0f);

                    utility += directionChange * repositionWeight * 3.0f;
                }
            }

            return utility;
        }

        private static bool TryResolvePlanningCoordinate(
            UnitBehavior target,
            AiUnitTacticDirective directive,
            out Vector2Int coordinate)
        {
            coordinate = Vector2Int.zero;

            if (directive != null)
            {
                if (directive.HasTargetCoordinate)
                {
                    coordinate = directive.TargetCoordinate;

                    return true;
                }

                if (directive.HasReferenceCoordinate)
                {
                    coordinate = directive.ReferenceCoordinate;

                    return true;
                }
            }

            if (target == null || target.GetTacticalMapUnitBehavior() == null)
            {
                return false;
            }

            coordinate = target.GetTacticalMapUnitBehavior().GetCurrentCoordinate();

            return true;
        }

        private static List<Vector2Int> ReconstructPath(
            SearchKey start,
            SearchKey goal,
            Dictionary<SearchKey, SearchKey> parents)
        {
            List<Vector2Int> path = new List<Vector2Int>();
            SearchKey current = goal;

            path.Add(current.Coordinate);

            while (!current.Equals(start) && parents.TryGetValue(current, out SearchKey parent))
            {
                current = parent;
                path.Add(current.Coordinate);
            }

            path.Reverse();

            return path;
        }

        /// <summary>
        /// 探索中の経路から、新しい候補に再訪回数と狙撃位置を引き継ぎます。
        /// </summary>
        private static OpenNode CreateNeighborNode(OpenNode current, Vector2Int coordinate, int step, int climbPrana,
            float cost, bool isRevisit)
        {
            return new OpenNode
            {
                Key = new SearchKey
                {
                    Coordinate = coordinate,
                    Step = step,
                    ClimbPrana = climbPrana,
                    SniperStopCount = current.Key.SniperStopCount
                },
                Cost = cost,
                RevisitCount = current.RevisitCount + (isRevisit ? 1 : 0),
                FirstSniperStop = current.FirstSniperStop,
                SecondSniperStop = current.SecondSniperStop
            };
        }

        /// <summary>
        /// マクロで確定した経路と、その経路上で使用する狙撃位置を記録します。
        /// </summary>
        private static void CompleteRoute(AiUnitPlan plan, SearchKey start, OpenNode destination,
            Dictionary<SearchKey, SearchKey> parents)
        {
            plan.Path.AddRange(ReconstructPath(start, destination.Key, parents));
            if (destination.Key.SniperStopCount > 0)
            {
                plan.SniperPositions.Add(destination.FirstSniperStop);
            }

            if (destination.Key.SniperStopCount > 1)
            {
                plan.SniperPositions.Add(destination.SecondSniperStop);
            }
        }

        /// <summary>
        /// 確定した交戦経路の先に、行動力と盤面の制約を満たす予備区間を確保します。
        /// </summary>
        /// <param name="reservedActionPoints">
        /// 罠の設置など、元の作戦を実行するために必須の行動力です。
        /// </param>
        internal void AppendReserveRoute(AiUnitPlan plan, UnitBehavior self, AiReservationTable reservations,
            AiDangerEvaluator danger, int reservedActionPoints = 0)
        {
            int originalCount = plan.Path.Count;
            if (originalCount == 0 || originalCount > k_MinimumPlannedSteps)
            {
                return;
            }

            UnitStatus status = self.GetUnitStatus();
            float moveCost = ReadMoveCost(status);
            float moveBudget = Mathf.Max(0.0f, status.ActionPoint - reservedActionPoints);
            int goalSteps = moveCost > 0.001f
                ? Mathf.FloorToInt(Mathf.Min(k_MinimumPlannedSteps, moveBudget / moveCost))
                : k_MinimumPlannedSteps;
            if (originalCount > goalSteps)
            {
                return;
            }

            var visits = new Dictionary<Vector2Int, int>();
            SearchKey current = new SearchKey { Coordinate = plan.Path[0] };
            foreach (Vector2Int cell in plan.Path)
            {
                if (current.Step > 0)
                {
                    if (!TryReserveClimbPrana(self, current, cell, out int climbPrana))
                    {
                        return;
                    }

                    current.ClimbPrana = climbPrana;
                }

                visits.TryGetValue(cell, out int visitCount);
                visits[cell] = visitCount + 1;
                current.Coordinate = cell;
                current.Step++;
            }

            current.Step--;
            var best = new List<Vector2Int>(plan.Path);
            int maximumClimbHeight = ResolveMaximumClimbHeight(self);
            int remainingNodes = k_ReserveSearchNodes;
            if (!TryExtendRoute(plan.Path, best, visits, current, goalSteps, 0, maximumClimbHeight,
                    self, reservations, danger, ref remainingNodes))
            {
                remainingNodes = k_ReserveSearchNodes;
                TryExtendRoute(plan.Path, best, visits, current, goalSteps, 1, maximumClimbHeight,
                    self, reservations, danger, ref remainingNodes);
            }

            plan.ReserveRouteSteps = best.Count - originalCount;
            for (int i = originalCount; i < best.Count; i++)
            {
                plan.Path.Add(best[i]);
            }
        }

        /// <summary>
        /// 残り予算の範囲で未訪問マスを優先し、行き止まりでは別の分岐を探索します。
        /// </summary>
        private bool TryExtendRoute(List<Vector2Int> path, List<Vector2Int> best, Dictionary<Vector2Int, int> visits,
            SearchKey current, int goalSteps, int allowedPriorVisits, int maximumClimbHeight, UnitBehavior self,
            AiReservationTable reservations, AiDangerEvaluator danger, ref int remainingNodes)
        {
            if (path.Count > best.Count)
            {
                best.Clear();
                best.AddRange(path);
            }

            if (current.Step >= goalSteps)
            {
                return true;
            }

            if (remainingNodes-- <= 0)
            {
                return false;
            }

            var candidates = new List<(SearchKey Key, int Visits, float Danger)>();
            int nextStep = current.Step + 1;
            foreach (Vector2Int cell in _board.GetNeighbors(current.Coordinate))
            {
                visits.TryGetValue(cell, out int visitCount);
                if (visitCount > allowedPriorVisits || !_board.CanStep(current.Coordinate, cell, maximumClimbHeight) ||
                    _board.IsOccupied(cell, self) ||
                    reservations?.IsMoveReserved(nextStep, current.Coordinate, cell, self.PlayerId) == true ||
                    !TryReserveClimbPrana(self, current, cell, out int climbPrana))
                {
                    continue;
                }

                var key = new SearchKey { Coordinate = cell, Step = nextStep, ClimbPrana = climbPrana };
                candidates.Add((key, visitCount, danger.Evaluate(cell)));
            }

            candidates.Sort((left, right) =>
            {
                int byVisits = left.Visits.CompareTo(right.Visits);
                return byVisits != 0 ? byVisits : left.Danger.CompareTo(right.Danger);
            });

            foreach (var candidate in candidates)
            {
                Vector2Int cell = candidate.Key.Coordinate;
                visits[cell] = candidate.Visits + 1;
                path.Add(cell);
                bool reachedGoal = TryExtendRoute(path, best, visits, candidate.Key, goalSteps, allowedPriorVisits,
                    maximumClimbHeight, self, reservations, danger, ref remainingNodes);
                path.RemoveAt(path.Count - 1);
                visits[cell] = candidate.Visits;
                if (reachedGoal)
                {
                    return true;
                }

                if (remainingNodes <= 0)
                {
                    break;
                }
            }

            return false;
        }

        /// <summary>
        /// 同じ経路ですでに通った座標への再訪を検出します。
        /// </summary>
        private static bool RouteContains(SearchKey current, Vector2Int coordinate,
            Dictionary<SearchKey, SearchKey> parents)
        {
            while (current.Coordinate != coordinate)
            {
                if (!parents.TryGetValue(current, out SearchKey parent))
                {
                    return false;
                }

                current = parent;
            }

            return true;
        }

        /// <summary>
        /// 現在のターンで支払える行動力から、攻撃と射撃位置変更の予算を残します。
        /// </summary>
        private static int ResolveMaximumSteps(UnitBehavior unit, AiRoleProfile profile, AiWeaponProfile plannedWeapon,
            AiUnitTacticDirective directive)
        {
            UnitStatus status = unit.GetUnitStatus();
            float actionPoint = Mathf.Max(0.0f, status.ActionPoint);
            float moveCost = ReadMoveCost(status);
            int searchLimit = Mathf.Clamp(Mathf.CeilToInt(k_BasePlanningSteps * profile.PathLengthMultiplier),
                k_BasePlanningSteps, k_MaximumPlanningSteps);
            if (moveCost <= 0.001f)
            {
                return searchLimit;
            }

            float attackCost = directive?.SuppressWeaponUse != true ? plannedWeapon?.ActionPointCost ?? 0 : 0;
            int minimumMoves = plannedWeapon?.WeaponRole == AiUnitRole.Sniper ? 1 : k_ReservedRepositionSteps + 1;
            float attackReserve = actionPoint >= attackCost * 2.0f + minimumMoves * moveCost
                ? attackCost * 2.0f : attackCost;
            float movementBudget = Mathf.Max(0.0f, actionPoint - attackReserve);
            int affordableSteps = Mathf.FloorToInt(movementBudget / moveCost);
            int reserve = directive?.HasTrapPlacement == true || directive?.ForceReposition == true
                ? 0
                : Math.Min(k_ReservedRepositionSteps, Mathf.Max(0, affordableSteps - 1));
            return Mathf.Clamp(affordableSteps - reserve, 0, searchLimit);
        }

        /// <summary>
        /// ユニットの1マス分の移動行動力を取得します。
        /// </summary>
        private static float ReadMoveCost(UnitStatus status)
        {
            return AiReflection.ReadFloat(status, 1.0f,
                "MoveProactivenessCost", "MovementCost", "MoveCost", "_moveProactivenessCost");
        }

        /// <summary>
        /// 位置変更を指示された場合だけ、歩数ではなく開始地点からの移動量を優先します。
        /// </summary>
        private static float ResolveMinimumPlannedDisplacement(int maximumSteps, AiUnitTacticDirective directive)
        {
            if (directive?.ForceReposition != true || maximumSteps == 0)
            {
                return 0.0f;
            }

            return Mathf.Min(maximumSteps, Mathf.Max(1.0f, directive.MinimumRepositionSteps * 0.5f));
        }

        /// <summary>
        /// アルトゥスを使う登坂の累積消費を計上し、途中で不足する経路を除外します。
        /// </summary>
        private bool TryReserveClimbPrana(UnitBehavior self, SearchKey current, Vector2Int destination, out int reserved)
        {
            reserved = current.ClimbPrana;
            if (!self.TryGetHopperClimbCost(_board.GetFloor(current.Coordinate), _board.GetFloor(destination),
                false, out int cost))
            {
                return false;
            }
            long total = (long)reserved + cost;
            if (total > int.MaxValue || (total > 0 && !AiOptionTacticsPolicy.CanSpend(0, 0,
                self.GetUnitStatus().CurrentHealth, self.GetUnitStatus().MaxHealth, total, 0)))
            {
                return false;
            }
            reserved = (int)total;
            return true;
        }

        /// <summary>
        /// このUnitの装備と現在のプラーナを反映した登坂上限を取得します。
        /// </summary>
        private static int ResolveMaximumClimbHeight(UnitBehavior unit)
        {
            return unit != null ? unit.MaximumClimbStep : 2;
        }
    }
}
