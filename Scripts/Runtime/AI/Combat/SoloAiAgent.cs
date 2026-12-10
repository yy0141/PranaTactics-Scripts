using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Controls;
using PranaTactics.Board;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.UI.Gameplay;
using PranaTactics.Unit;
using PranaTactics.Pranam;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 1体のCPUについて、公開情報からMicro入力を生成します。
    /// 射程と方向はMapUnit、直接視認はMicroUnitで判定します。
    /// </summary>
    public sealed class SoloAiAgent
    {
        private enum MovementPace
        {
            Cruise,
            Caution,
            ShortHold
        }

        private const float k_SwitchUtilityMargin = 2.5f;

        private const float k_MainFireInterval = 0.10f;

        private const float k_SubFireInterval = 0.12f;

        private const float k_FireLaneRefreshInterval = 0.12f;
        private readonly Dictionary<(int TargetId, AiWeaponProfile Weapon), bool> _fireLaneCache = new();
        private float _nextFireLaneRefresh;
        private bool _isRelocatingSniper;
        private bool _isHoldingPlannedSniperPosition;
        private IReadOnlyList<Vector2Int> _plannedSniperPositions = System.Array.Empty<Vector2Int>();
        private int _plannedSniperActionPointCost;
        /// <summary>
        /// マクロで交戦経路の後ろに確保した予備区間のマス数です。
        /// </summary>
        private int _reserveRouteSteps;

        private int _nextSniperPositionIndex;
        private float _sniperPositionHoldUntil;
        private int _sniperShotsBeforeHold;

        private const float k_SniperPositionHoldSeconds = 5.0f;

        /// <summary>
        /// 交戦機会や被弾の後、攻撃用スロットを維持する時間です。
        /// </summary>
        private const float k_EngagementContinuationSeconds = 6.0f;

        /// <summary>
        /// 観測済みの接近攻撃です。
        /// </summary>
        private AttackPrediction _attackPrediction;

        /// <summary>
        /// 敵を一瞬見失っても隠密へ戻らないための交戦期限です。
        /// </summary>
        private float _engagementUntil = float.NegativeInfinity;

        /// <summary>
        /// 前回の入力更新で交戦状態だったかどうかです。
        /// </summary>
        private bool _wasEngaged;

        /// <summary>
        /// 初動または交戦終了時の抽選によって隠密を許可するかどうかです。
        /// </summary>
        private bool _useStealthOutsideCombat = true;

        /// <summary>
        /// 攻防の周期をずらすための交戦経過時間です。
        /// </summary>
        private float _combatSeconds;

        /// <summary>
        /// 現在の攻防方針です。
        /// </summary>
        private AiCombatStance _combatStance = AiCombatStance.Conceal;

        /// <summary>
        /// 初動と交戦終了時の抽選に応じて隠密用スロットを維持します。
        /// </summary>
        private bool _shouldMaintainStealth = true;

        /// <summary>
        /// 攻撃開始後の短い発射待ちを隠密への切り替えで中断しないための時刻です。
        /// </summary>
        private float _lastReadyAttackTime = float.NegativeInfinity;

        /// <summary>
        /// 隠密を維持したまま準備する攻撃用の視点です。
        /// </summary>
        private bool _concealedPerspectiveMain = true;

        /// <summary>
        /// 防御候補の方向数です。
        /// </summary>
        private int _threatDirectionCount;

        /// <summary>
        /// 弾が消えた直後の防御切り替えを抑える脅威の保持期限です。
        /// </summary>
        private float _threatMemoryUntil = float.NegativeInfinity;

        /// <summary>
        /// 直近で観測した接近弾数です。
        /// </summary>
        private int _recentThreatCount;

        /// <summary>
        /// 直近で観測した攻撃方向数です。
        /// </summary>
        private int _recentThreatDirectionCount;

        private readonly UnitBehavior _self;

        private readonly AiWeaponSelector _weaponSelector;

        private readonly AiWorldStateProvider _worldState;

        private readonly AiDifficultyProfile _difficulty;

        /// <summary>
        /// 設置地点へ到着したときの経路予測と罠の再評価を担当します。
        /// </summary>
        private readonly AiTrapTacticsPlanner _trapPlanner = new();

        /// <summary>
        /// 同じ設置計画の入力を裁定待ちの間に再送しないための状態です。
        /// </summary>
        private bool _trapPlacementIssued;

        /// <summary>
        /// 発動して罠本体が消えても設置成功を確認できる、入力前の成功回数です。
        /// </summary>
        private int _trapPlacementCountBeforeRequest;

        /// <summary>
        /// 拒否された設置の再試行間隔です。
        /// </summary>
        private float _trapRetryTimer;

        private UnitBehavior _target;

        private string _teamTaskId = AiTeamTaskIds.EngagePrimary;

        private List<AiWeaponProfile> _mainWeapons;

        private List<AiWeaponProfile> _subWeapons;

        private AiWeaponProfile _selectedMain;

        private AiWeaponProfile _selectedSub;

        private float _selectedMainUtility = float.NegativeInfinity;

        private float _selectedSubUtility = float.NegativeInfinity;

        private float _weaponDecisionTimer;

        private float _targetDecisionTimer;

        private bool _hasAttackOpportunity;

        private float _mainFireTimer;

        private float _subFireTimer;

        /// <summary>
        /// 現在のMain武器で攻撃入力を継続した時間です。
        /// </summary>
        private float _mainAttackSeconds;

        /// <summary>
        /// 現在のSub武器で攻撃入力を継続した時間です。
        /// </summary>
        private float _subAttackSeconds;

        private float _reactionTimer;

        /// <summary>
        /// デコイの連続使用を避け、次に生成を検討する時刻です。
        /// </summary>
        private float _nextDecoyTime;

        /// <summary>
        /// 強化レーダーの索敵判断を再試行する時刻です。
        /// </summary>
        private float _nextRadarTime;

        /// <summary>
        /// 移動中の加速を再検討する時刻です。
        /// </summary>
        private float _nextAccelerationTime;

        /// <summary>
        /// 加速中も固定する発動元スロットと、予測された攻撃に対する退避の期間です。
        /// </summary>
        private AiWeaponProfile _accelerationSource;
        private float _evasionUntil;
        private float _nextEvasionTime;

        /// <summary>
        /// デコイを残した後、攻撃より隠密による離脱を優先する期間です。
        /// </summary>
        private float _decoyConcealUntil;

        /// <summary>
        /// 高台へ隠密接近した後、初弾の照準が整うまで待つ期間です。
        /// </summary>
        private float _altitudeAmbushUntil;

        private bool IsAccelerating => _accelerationSource != null &&
            BoardManager.Instance?.Acceleration?.IsActive(_self.PlayerId) == true;

        private float _mainAimError;

        private float _subAimError;

        private float _movementPaceTimer;

        private int _decisionSequence;

        private int _movementDecisionSequence;

        private int _microSequence;

        private bool _wasMainHolding;

        private bool _wasSubHolding;

        private bool _isReadyForCoordinatedStrike;

        private bool _isCoordinatedFireAuthorized;

        private AiUnitTacticDirective _tacticalDirective;

        private MovementPace _movementPace = MovementPace.Cruise;

        public SoloAiAgent(UnitBehavior self, AiWorldStateProvider worldState, AiDifficultyProfile difficulty)
        {
            _self = self;
            _worldState = worldState ?? new AiWorldStateProvider();
            _difficulty = difficulty ?? AiDifficultyProfile.Create(AiDifficulty.Normal);
            _weaponSelector = new AiWeaponSelector();
        }

        public SoloAiAgent(UnitBehavior self) : this(
            self,
            new AiWorldStateProvider(),
            AiDifficultyProfile.Create(
            AiDifficulty.Normal))
        {
        }

        public UnitBehavior Unit => _self;

        public string RoleId => AiRoleResolver.ResolveRoleId(_self);

        public AiRoleDefinition RoleDefinition => AiDefinitionRegistry.GetRole(RoleId);

        public AiRoleProfile RoleProfile => AiRoleProfile.Create(RoleId);

        public AiUnitRole Role => RoleDefinition.LegacyRole;

        public UnitBehavior Target => _target;

        public string TeamTaskId => _teamTaskId;

        public AiUnitTacticDirective TacticalDirective => _tacticalDirective != null ? _tacticalDirective.Clone() : null;

        public bool IsReadyForCoordinatedStrike => _isReadyForCoordinatedStrike;

        public int MinimumCoordinatedParticipants => _tacticalDirective != null ? Mathf.Max(
            2,
            _tacticalDirective.MinimumCoordinatedParticipants) : 2;

        public void SetTarget(UnitBehavior target)
        {
            int oldId = _target != null ? _target.PlayerId : -1;
            int newId = target != null ? target.PlayerId : -1;

            _target = target;

            if (oldId != newId)
            {
                _hasAttackOpportunity = false;
                _reactionTimer = _difficulty.ReactionTime;
                _weaponDecisionTimer = 0.0f;
            }
        }

        public void SetTeamTask(string taskId)
        {
            _teamTaskId = string.IsNullOrWhiteSpace(taskId) ? AiTeamTaskIds.SelfPreserve : taskId;
        }

        public void ApplyTacticalDirective(AiUnitTacticDirective directive)
        {
            SetPlannedMovement(null);
            _trapPlacementIssued = false;
            _trapRetryTimer = 0.0f;
            _targetDecisionTimer = 0.0f;
            _fireLaneCache.Clear();
            _nextFireLaneRefresh = 0.0f;
            _tacticalDirective = directive != null ? directive.Clone() : null;
            SetTeamTask(_tacticalDirective != null ? _tacticalDirective.TaskId : AiTeamTaskIds.SelfPreserve);
            SetTarget(_tacticalDirective != null ? _tacticalDirective.Target : null);
            _isReadyForCoordinatedStrike = false;
            _isCoordinatedFireAuthorized = false;
        }

        /// <summary>
        /// マクロで決めた狙撃位置と予備区間をミクロの移動判断に引き継ぎます。
        /// </summary>
        internal void SetPlannedMovement(AiUnitPlan plan)
        {
            _plannedSniperPositions = plan == null ? System.Array.Empty<Vector2Int>() : plan.SniperPositions;
            _plannedSniperActionPointCost = plan?.SniperActionPointCost ?? 0;
            _reserveRouteSteps = plan?.ReserveRouteSteps ?? 0;
            _nextSniperPositionIndex = 0;
            _sniperPositionHoldUntil = 0.0f;
            _isHoldingPlannedSniperPosition = false;
        }

        internal int ReserveRouteSteps => _reserveRouteSteps;

        public void SetCoordinatedFireAuthorization(bool authorized)
        {
            _isCoordinatedFireAuthorized = authorized;
        }

        public void OnMicroPhaseEntered()
        {
            UpdatePostCombatStealth(false);
            _engagementUntil = float.NegativeInfinity;
            _combatSeconds = 0.0f;
            _combatStance = AiCombatStance.Conceal;
            _shouldMaintainStealth = _useStealthOutsideCombat;
            _lastReadyAttackTime = float.NegativeInfinity;
            _attackPrediction = _self != null ? _self.GetMicroUnitBehavior()?.GetAttackPrediction() : null;
            _threatMemoryUntil = float.NegativeInfinity;
            _recentThreatCount = 0;
            _recentThreatDirectionCount = 0;
            _targetDecisionTimer = 0.0f;
            _hasAttackOpportunity = false;
            _weaponDecisionTimer = 0.0f;
            _mainFireTimer = 0.0f;
            _subFireTimer = 0.0f;
            _nextAccelerationTime = 0.0f;
            _nextRadarTime = 0.0f;
            _nextDecoyTime = 0.0f;
            _accelerationSource = null;
            _evasionUntil = 0.0f;
            _nextEvasionTime = 0.0f;
            _decoyConcealUntil = 0.0f;
            _altitudeAmbushUntil = 0.0f;
            _mainAttackSeconds = 0.0f;
            _subAttackSeconds = 0.0f;
            _reactionTimer = _difficulty.ReactionTime;
            _selectedMainUtility = float.NegativeInfinity;
            _selectedSubUtility = float.NegativeInfinity;
            _selectedMain = null;
            _selectedSub = null;
            _wasMainHolding = false;
            _wasSubHolding = false;
            _isReadyForCoordinatedStrike = false;
            _isCoordinatedFireAuthorized = false;
            _mainWeapons = null;
            _subWeapons = null;
            _decisionSequence = 0;
            _movementDecisionSequence = 0;
            _movementPace = MovementPace.Cruise;
            _movementPaceTimer = 0.0f;
            _microSequence++;
            RebuildWeaponProfiles();
            RefreshAimError();
            if (_self != null && UnitManager.Instance != null &&
                UnitManager.Instance.IsAIWeaponUsageEnabled(_self.PlayerId) &&
                MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro)
            {
                SelectWeapons(0.0f, null);
            }
        }

        public UnitInputState GetInputState()
        {
            UnitInputState state = UnitInputState.CreateDefault();

            if (_self == null || _self.GetUnitStatus() == null || MatchPhaseManager.Instance == null ||
                MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Micro)
            {
                _isReadyForCoordinatedStrike = false;
                ApplyReleases(ref state, false, false);

                return state;
            }

            UnitManager unitManager = UnitManager.Instance;
            float deltaTime = Time.deltaTime;

            _targetDecisionTimer -= deltaTime;
            UpdateMovementPace(deltaTime);
            ApplyMovementPace(ref state);

            if (unitManager == null || !unitManager.IsAIWeaponUsageEnabled(_self.PlayerId))
            {
                _hasAttackOpportunity = false;
                ApplyMovementPace(ref state);
                _isReadyForCoordinatedStrike = false;
                ApplyReleases(ref state, false, false);

                return state;
            }

            _weaponDecisionTimer -= deltaTime;
            _mainFireTimer -= deltaTime;
            _subFireTimer -= deltaTime;
            _reactionTimer -= deltaTime;

            MicroUnitBehavior micro = _self.GetMicroUnitBehavior();
            bool isHoldingSniperPosition = false;
            bool shouldRelocate = false;
            if (micro != null && unitManager.IsAIMoveEnabled(_self.PlayerId))
            {
                bool hasPlannedPosition = UpdatePlannedSniperPosition(micro, out isHoldingSniperPosition);
                shouldRelocate = hasPlannedPosition ? !isHoldingSniperPosition : ShouldFollowSniperRelocationRoute(micro);
            }

            if (_isRelocatingSniper != shouldRelocate || _isHoldingPlannedSniperPosition != isHoldingSniperPosition)
            {
                _isRelocatingSniper = shouldRelocate;
                _isHoldingPlannedSniperPosition = isHoldingSniperPosition;
                _weaponDecisionTimer = 0.0f;
            }

            if (micro != null && micro.IsSniperAimLocked)
            {
                state.IsStopping = true;
                state.IsWalking = false;
                _isReadyForCoordinatedStrike = false;
                ApplyReleases(ref state, false, false);

                return state;
            }

            AiWorldSnapshot snapshot = _worldState.BuildSnapshot(_self.GetTeamId());
            bool hasVisibleOptionThreat = HasVisibleOptionThreat(snapshot);
            UpdateAccelerationEvasion();
            if (!_isHoldingPlannedSniperPosition && TryApplyAcceleration(ref state, hasVisibleOptionThreat))
            {
                return state;
            }
            bool prioritizeConcealment = HasObscura() && (hasVisibleOptionThreat ||
                Time.time - _self.LastIncomingDamageTime <= 1.5f ||
                _self.Status.CurrentHealth < _self.Status.MaxHealth * 0.55f);
            if (!_isHoldingPlannedSniperPosition && !IsAccelerating && !_hasAttackOpportunity && prioritizeConcealment &&
                TryApplyDecoyDeployment(ref state, snapshot, hasVisibleOptionThreat))
            {
                return state;
            }
            if (!_isHoldingPlannedSniperPosition && !IsAccelerating && Time.time >= _decoyConcealUntil &&
                TryApplyRadarActivation(ref state, snapshot, hasVisibleOptionThreat))
            {
                return state;
            }
            if (!_isHoldingPlannedSniperPosition && !IsAccelerating && !_hasAttackOpportunity &&
                TryApplyDecoyDeployment(ref state, snapshot, hasVisibleOptionThreat))
            {
                return state;
            }
            if (!IsAccelerating && Time.time >= _decoyConcealUntil && TryApplyTrapPlacement(ref state, snapshot))
            {
                return state;
            }

            UnitBehavior validTarget = ResolveValidTarget(_target, snapshot);

            if (validTarget != _target)
            {
                SetTarget(validTarget);
            }

            if (_target == null || _self.GetMicroUnitBehavior() == null)
            {
                UpdateSurvivalStance(false, deltaTime);
                SelectWeapons(0.0f, null);
                _hasAttackOpportunity = false;
                ApplyMovementPace(ref state);
                _isReadyForCoordinatedStrike = false;
                ApplyMainFire(ref state, CanUseDefense(_selectedMain));
                ApplySubFire(ref state, CanUseDefense(_selectedSub));

                return state;
            }

            float distance = GetTargetMapDistance();
            AiPublicUnitState targetState = snapshot.FindEnemy(_target.PlayerId);
            bool directlyVisible = targetState != null &&
                targetState.ContactState >= AiContactState.MapTracked &&
                AiVisibilityEvaluator.CanDirectlySee(
                _self,
                _target);
            AiWeaponSelectionContext selectionContext = new AiWeaponSelectionContext(
                targetState != null ? targetState.ContactState : AiContactState.Unknown,
                directlyVisible,
                targetState != null &&
                targetState.IsMoving,
                targetState != null ? targetState.ObservedSpeed : 0.0f);
            selectionContext.ObservedEnemies = snapshot.Enemies;
            selectionContext.TargetPlayerId = targetState != null ? targetState.PlayerId : -1;
            selectionContext.HasClearFireLane = weapon =>
                (!_isRelocatingSniper || weapon.Data is not SniperPranamData) &&
                (!_isHoldingPlannedSniperPosition || weapon.Data is SniperPranamData) && HasClearFireLane(_target, weapon);

            bool canAttackTarget = CanAttackTargetWithWeapons(
                _mainWeapons, targetState, distance, directlyVisible, _self.GetUnitStatus().CurrentHealth) ||
                CanAttackTargetWithWeapons(
                    _subWeapons, targetState, distance, directlyVisible, _self.GetUnitStatus().CurrentHealth);
            UpdateSurvivalStance(canAttackTarget, deltaTime);
            if (_weaponDecisionTimer <= 0.0f || _shouldMaintainStealth)
            {
                bool shouldRefreshAimError = _weaponDecisionTimer <= 0.0f;
                SelectWeapons(distance, selectionContext, targetState);
                if (shouldRefreshAimError)
                {
                    RefreshAimError();
                    _weaponDecisionTimer = _difficulty.DecisionInterval;
                }
            }

            float mainTargetAngle = GetSignedMapAngleToTarget(
                _selectedMain?.RuntimePranam != null
                    ? _selectedMain.RuntimePranam.transform
                    : micro.GetMainPranamTransform());
            float subTargetAngle = GetSignedMapAngleToTarget(
                _selectedSub?.RuntimePranam != null
                    ? _selectedSub.RuntimePranam.transform
                    : micro.GetSubPranamTransform());
            float mainAngle = mainTargetAngle + ClampWeaponAimError(_selectedMain, _mainAimError);
            float subAngle = subTargetAngle + ClampWeaponAimError(_selectedSub, _subAimError);
            float pitchAngle = GetCameraPitchAngleToTarget(micro);

            float pitchInput = Mathf.Clamp(pitchAngle / 10.0f, -1.0f, 1.0f);

            state.PrimaryAxis = new Vector2(
                Mathf.Clamp(mainAngle / 10.0f, -1.0f, 1.0f),
                pitchInput);
            state.SecondaryAxis = new Vector2(
                Mathf.Clamp(subAngle / 10.0f, -1.0f, 1.0f),
                pitchInput);
            ApplyAttackPerspective(ref state, micro, distance);
            bool reactionComplete = _reactionTimer <= 0.0f;

            _hasAttackOpportunity = canAttackTarget;
            ApplyMovementPace(ref state);
            bool canMainFire = CanUseDefense(_selectedMain) ||
                (reactionComplete && IsWeaponAimAligned(_selectedMain, mainTargetAngle) &&
                CanUseWeapon(
                _selectedMain,
                distance,
                targetState,
                directlyVisible));
            bool canSubFire = CanUseDefense(_selectedSub) ||
                (reactionComplete && IsWeaponAimAligned(_selectedSub, subTargetAngle) &&
                CanUseWeapon(
                _selectedSub,
                distance,
                targetState,
                directlyVisible));

            if (_shouldMaintainStealth || _self.IsStealthActive)
            {
                canMainFire = false;
                canSubFire = false;
            }

            if (state.ShouldSwitchPerspective)
            {
                canMainFire &= _selectedMain != null && _selectedMain.UseMode == AiWeaponUseMode.Defense;
                canSubFire &= _selectedSub != null && _selectedSub.UseMode == AiWeaponUseMode.Defense;
            }

            bool isCoordinatedStrike = _teamTaskId == AiTeamTaskIds.CoordinatedStrike;

            _isReadyForCoordinatedStrike = isCoordinatedStrike &&
                ((_shouldMaintainStealth && _isReadyForCoordinatedStrike) ||
                    (canMainFire && _selectedMain?.UseMode == AiWeaponUseMode.Attack) ||
                    (canSubFire && _selectedSub?.UseMode == AiWeaponUseMode.Attack));

            if ((isCoordinatedStrike && !_isCoordinatedFireAuthorized) ||
                (_tacticalDirective != null && _tacticalDirective.SuppressWeaponUse))
            {
                canMainFire &= _selectedMain != null && _selectedMain.UseMode == AiWeaponUseMode.Defense;
                canSubFire &= _selectedSub != null && _selectedSub.UseMode == AiWeaponUseMode.Defense;
            }

            if (canMainFire && canSubFire &&
                _selectedMain?.UseMode == AiWeaponUseMode.Attack && _selectedSub?.UseMode == AiWeaponUseMode.Attack &&
                !CanPreserveTacticalResources(_selectedMain, _selectedSub))
            {
                if (_selectedMainUtility >= _selectedSubUtility)
                {
                    canSubFire = false;
                }
                else
                {
                    canMainFire = false;
                }
            }

            ApplyMainFire(ref state, canMainFire);
            ApplySubFire(ref state, canSubFire);
            ApplyMobileAttackMovement(ref state, canMainFire, canSubFire);
            ApplyStationaryAttackHold(
                ref state,
                CanUseWeapon(_selectedMain, distance, targetState, directlyVisible),
                CanUseWeapon(_selectedSub, distance, targetState, directlyVisible));
            _mainAttackSeconds += canMainFire && _selectedMain?.UseMode == AiWeaponUseMode.Attack ? deltaTime : 0.0f;
            _subAttackSeconds += canSubFire && _selectedSub?.UseMode == AiWeaponUseMode.Attack ? deltaTime : 0.0f;

            return state;
        }

        /// <summary>
        /// 移動時間を短縮できる経路でヴェロスを使い、効果中は発動元の兵装選択を維持します。
        /// </summary>
        private bool TryApplyAcceleration(ref UnitInputState state, bool hasVisibleThreat)
        {
            BoardAccelerationManager acceleration = BoardManager.Instance?.Acceleration;
            if (acceleration == null)
            {
                return false;
            }
            if (acceleration.IsActive(_self.PlayerId))
            {
                state.IsStopping = false;
                state.IsWalking = false;
                return false;
            }
            if (_accelerationSource != null)
            {
                _accelerationSource = null;
                _weaponDecisionTimer = 0.0f;
            }
            if (Time.time < _nextAccelerationTime || _reactionTimer > 0.0f ||
                ((Time.time < _decoyConcealUntil || Time.time < _altitudeAmbushUntil) && Time.time >= _evasionUntil) ||
                (_tacticalDirective != null && _tacticalDirective.SuppressWeaponUse) ||
                _self.MicroUnitBehavior.IsMovementLocked || _self.MicroUnitBehavior.IsAirborne ||
                _self.Status.MigrationPath == null || _self.Status.MigrationPath.Count == 0)
            {
                return false;
            }
            _nextAccelerationTime = Time.time + 0.5f;
            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }
            foreach (List<AiWeaponProfile> side in new[] { _mainWeapons, _subWeapons })
            {
                if (side == null)
                {
                    continue;
                }
                foreach (AiWeaponProfile weapon in side)
                {
                    if (weapon?.RuntimePranam is not Accelerate accelerate || accelerate.Data == null ||
                        !accelerate.IsRuntimeReady || !CanSpendOption(accelerate.Data) ||
                        !ShouldUseAcceleration(weapon, accelerate.Data, hasVisibleThreat) ||
                        !AiSlotSwitcher.TrySelect(_self, weapon.IsMain, weapon.Slot) || !accelerate.CanActivate())
                    {
                        continue;
                    }
                    if (weapon.IsMain)
                    {
                        _selectedMain = weapon;
                    }
                    else
                    {
                        _selectedSub = weapon;
                    }
                    state.IsStopping = false;
                    state.IsWalking = false;
                    _accelerationSource = weapon;
                    _weaponDecisionTimer = 0.0f;
                    ApplyMainFire(ref state, weapon.IsMain);
                    ApplySubFire(ref state, !weapon.IsMain);
                    _nextAccelerationTime = Time.time + accelerate.Data.Duration + accelerate.Data.RecoveryTime + 0.5f;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// オクルスで未知の敵を探し、過去位置を利用する場合は索敵範囲も確認します。
        /// </summary>
        private bool TryApplyRadarActivation(ref UnitInputState state, AiWorldSnapshot snapshot, bool hasVisibleThreat)
        {
            if (Time.time < _nextRadarTime || _reactionTimer > 0.0f || hasVisibleThreat ||
                (_tacticalDirective != null && _tacticalDirective.SuppressWeaponUse) || _self.MicroUnitBehavior.IsMovementLocked ||
                BoardManager.Instance?.Radars == null || BoardManager.Instance.Radars.IsActive(_self.PlayerId))
            {
                return false;
            }
            _nextRadarTime = Time.time + 0.5f;
            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }
            foreach (List<AiWeaponProfile> side in new[] { _mainWeapons, _subWeapons })
            {
                if (side == null)
                {
                    continue;
                }
                foreach (AiWeaponProfile weapon in side)
                {
                    if (weapon?.RuntimePranam is not EnhancedRadar radar || radar.Data == null || !radar.IsRuntimeReady ||
                        !CanSpendOption(radar.Data) || !NeedsRadarSearch(snapshot, radar.Data.Radius) ||
                        !AiSlotSwitcher.TrySelect(_self, weapon.IsMain, weapon.Slot) || !radar.CanActivate())
                    {
                        continue;
                    }
                    if (weapon.IsMain)
                    {
                        _selectedMain = weapon;
                    }
                    else
                    {
                        _selectedSub = weapon;
                    }
                    _nextRadarTime = Time.time + Mathf.Max(radar.Data.Duration, radar.Data.RecoveryTime);
                    state.IsStopping = true;
                    state.IsWalking = false;
                    ApplyMainFire(ref state, weapon.IsMain);
                    ApplySubFire(ref state, !weapon.IsMain);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 敵を直接見ていないとき、シムラクルムを通常入力で生成して敵の索敵を惑わせます。
        /// </summary>
        private bool TryApplyDecoyDeployment(ref UnitInputState state, AiWorldSnapshot snapshot, bool hasVisibleThreat)
        {
            bool hasStealth = HasObscura();
            bool underPressure = Time.time - _self.LastIncomingDamageTime <= 1.5f ||
                Time.time < _engagementUntil || _self.Status.CurrentHealth < _self.Status.MaxHealth * 0.55f;
            bool isMoving = _self.Status.HasMigrationPath || _tacticalDirective?.ForceReposition == true;
            if (Time.time < _nextDecoyTime || !AiOptionTacticsPolicy.ShouldDeployDecoy(
                    HasLivingOptionContact(snapshot), hasStealth, hasVisibleThreat, isMoving, underPressure) ||
                _reactionTimer > 0.0f ||
                (_tacticalDirective != null && _tacticalDirective.SuppressWeaponUse) || _self.MicroUnitBehavior.IsMovementLocked)
            {
                return false;
            }
            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }
            _nextDecoyTime = Time.time + 0.5f;
            foreach (List<AiWeaponProfile> side in new[] { _mainWeapons, _subWeapons })
            {
                if (side == null)
                {
                    continue;
                }
                foreach (AiWeaponProfile weapon in side)
                {
                    if (weapon?.RuntimePranam is not Decoy decoy || decoy.Data == null ||
                        !decoy.IsRuntimeReady || !CanSpendOption(decoy.Data) ||
                        BoardManager.Instance?.Decoys == null ||
                        !BoardManager.Instance.Decoys.CanDeploy(_self.PlayerId, decoy.Data.MaximumPerTurn))
                    {
                        continue;
                    }
                    if (!AiSlotSwitcher.TrySelect(_self, weapon.IsMain, weapon.Slot) || !decoy.CanDeploy())
                    {
                        continue;
                    }
                    if (weapon.IsMain)
                    {
                        _selectedMain = weapon;
                    }
                    else
                    {
                        _selectedSub = weapon;
                    }
                    _nextDecoyTime = Time.time + Mathf.Max(hasStealth ? 8.0f : 4.0f, decoy.Data.RecoveryTime);
                    if (hasStealth)
                    {
                        _decoyConcealUntil = Time.time + decoy.Data.RecoveryTime + 3.0f;
                        _useStealthOutsideCombat = true;
                        _weaponDecisionTimer = 0.0f;
                        AiWeaponProfile stealth = _weaponSelector.SelectNonCombatSlot(
                            weapon.IsMain ? _subWeapons : _mainWeapons, true);
                        if (stealth?.RuntimePranam is Obscura obscura &&
                            AiSlotSwitcher.TrySelect(_self, stealth.IsMain, stealth.Slot))
                        {
                            obscura.SetAutomaticActivationAllowed(true);
                            ActivateSelectedStealth(stealth);
                            if (stealth.IsMain)
                            {
                                _selectedMain = stealth;
                            }
                            else
                            {
                                _selectedSub = stealth;
                            }
                        }
                    }
                    state.IsStopping = true;
                    state.IsWalking = false;
                    ApplyMainFire(ref state, weapon.IsMain);
                    ApplySubFire(ref state, !weapon.IsMain);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 加速が移動攻撃、退避または移動時間の短縮に役立つか確認します。
        /// </summary>
        private bool ShouldUseAcceleration(AiWeaponProfile source, AcceleratePranamData data, bool hasVisibleThreat)
        {
            if (IsFollowingReserveRoute && !hasVisibleThreat && Time.time >= _evasionUntil)
            {
                return false;
            }

            List<AiWeaponProfile> opposite = source.IsMain ? _subWeapons : _mainWeapons;
            bool movingAttack = hasVisibleThreat && opposite != null && opposite.Exists(IsMobileAttack);
            float distance = GetRemainingRouteDistance();
            return AiOptionTacticsPolicy.ShouldAccelerateInCombat(_self.Status.MoveSpeed, data.GroundMoveSpeed,
                    distance, movingAttack, Time.time < _evasionUntil) ||
                (!hasVisibleThreat && AiOptionTacticsPolicy.ShouldAccelerate(_self.Status.MoveSpeed, data.GroundMoveSpeed,
                    data.Duration, data.RecoveryTime, distance));
        }

        /// <summary>
        /// キャラクターロールではなく兵装データから、移動攻撃に使える兵装を判定します。
        /// </summary>
        private static bool IsMobileAttack(AiWeaponProfile weapon)
        {
            return weapon != null && weapon.IsUsable && weapon.UseMode == AiWeaponUseMode.Attack &&
                (weapon.Data is GunnerPranamData or ShooterPranamData ||
                    (weapon.Data is AttackerPranamData && !weapon.HasAbilityTag(AiAbilityTags.HighCommitment)));
        }

        /// <summary>
        /// 未選択スロットも含め、オブスクラを併用できるか確認します。
        /// </summary>
        private bool HasObscura()
        {
            return _mainWeapons?.Exists(weapon => weapon?.RuntimePranam is Obscura) == true ||
                _subWeapons?.Exists(weapon => weapon?.RuntimePranam is Obscura) == true;
        }

        /// <summary>
        /// 攻撃や罠の危険から予定経路に沿って離れられる場合に、加速を優先します。
        /// </summary>
        private void UpdateAccelerationEvasion()
        {
            UnitManager units = UnitManager.Instance;
            BoardManager owner = BoardManager.Instance;
            if (Time.time < _nextEvasionTime || units == null || owner == null || !units.IsAIMoveEnabled(_self.PlayerId) ||
                !_self.Status.TryGetNextMigrationCoordinate(out Vector2Int next) ||
                _self.MicroUnitBehavior.IsMovementLocked || _self.MicroUnitBehavior.IsAirborne ||
                (_mainWeapons?.Exists(weapon => weapon?.Data is AcceleratePranamData) != true &&
                    _subWeapons?.Exists(weapon => weapon?.Data is AcceleratePranamData) != true))
            {
                return;
            }
            _nextEvasionTime = Time.time + 0.25f;
            var board = new AiBoardAdapter();
            Vector2Int current = _self.MicroUnitBehavior.GetCurrentCoordinate();
            float spacing = board.GetCellSpacing(current);
            Vector3 offset = _self.TacticalMapUnitBehavior.transform.position - _self.MicroUnitBehavior.transform.position;
            var threats = new List<AiEvasionThreat>();
            _attackPrediction ??= _self.MicroUnitBehavior.GetAttackPrediction();
            if (_attackPrediction != null)
            {
                foreach (AttackPrediction.ThreatCluster cluster in _attackPrediction.CurrentClusters)
                {
                    if (cluster.Count > 0 && cluster.NearestTimeToImpact <= 1.5f)
                    {
                        threats.Add(new AiEvasionThreat
                        {
                            Position = cluster.PredictedImpactPosition + offset,
                            Radius = spacing * 1.25f
                        });
                    }
                }
            }
            if (owner?.Traps != null)
            {
                foreach (BoardTrapThreat trap in owner.Traps.CaptureTriggeredThreats(_self.PlayerId))
                {
                    threats.Add(new AiEvasionThreat
                    {
                        Position = board.GetWorldPosition(new Vector2Int(trap.X, trap.Y)),
                        Radius = Mathf.Max(spacing * 1.5f, trap.Radius)
                    });
                }
            }
            if (AiMicroEvasionPlanner.IsSaferStep(board.GetWorldPosition(current), board.GetWorldPosition(next), threats))
            {
                _evasionUntil = Time.time + 2.0f;
                _nextAccelerationTime = Mathf.Min(_nextAccelerationTime, Time.time);
            }
        }

        /// <summary>
        /// 移動継続用の行動力と生存用のプラーナを残して補助兵装を使えるか確認します。
        /// </summary>
        private bool CanSpendOption(OptionPranamData data)
        {
            int reserve = _self.Status.HasMigrationPath ? _self.Status.MoveProactivenessCost : 0;
            if (Time.time < _evasionUntil)
            {
                int unpaidSteps = _self.Status.MigrationPath.Count - (_self.Status.IsMovable ? 1 : 0);
                reserve *= Mathf.Clamp(unpaidSteps, 1, 2);
            }
            return data != null && AiOptionTacticsPolicy.CanSpend(_self.Status.Proactiveness, data.ActionPointCost,
                _self.Status.CurrentHealth, _self.Status.MaxHealth, data.PranaCost, reserve);
        }

        /// <summary>
        /// 補助兵装のために直接見えている敵への交戦を中断しないようにします。
        /// </summary>
        private bool HasVisibleOptionThreat(AiWorldSnapshot snapshot)
        {
            foreach (AiPublicUnitState enemy in snapshot.Enemies)
            {
                if (enemy != null && enemy.IsAlive && enemy.ContactState >= AiContactState.MapTracked &&
                    enemy.Unit != null && AiVisibilityEvaluator.CanDirectlySee(_self, enemy.Unit))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 全敵の撃破後にはデコイを生成しません。
        /// </summary>
        private static bool HasLivingOptionContact(AiWorldSnapshot snapshot)
        {
            foreach (AiPublicUnitState enemy in snapshot.Enemies)
            {
                if (enemy != null && enemy.IsAlive)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 未知の敵は現在地の周囲を走査し、過去に見た敵は記録された位置だけで有用性を判断します。
        /// </summary>
        private bool NeedsRadarSearch(AiWorldSnapshot snapshot, float radius)
        {
            Vector3 center = _self.TacticalMapUnitBehavior.transform.position;
            foreach (AiPublicUnitState enemy in snapshot.Enemies)
            {
                if (enemy == null || !enemy.IsAlive)
                {
                    continue;
                }
                if (enemy.ContactState == AiContactState.Unknown)
                {
                    return true;
                }
                if (enemy.ContactState == AiContactState.LastKnown && AiOptionTacticsPolicy.IsSearchPositionInRange(
                    enemy.MapWorldPosition.x - center.x, enemy.MapWorldPosition.z - center.z, radius))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 段差を含む残りの経路の水平距離を集計します。
        /// </summary>
        private float GetRemainingRouteDistance()
        {
            BoardManager board = BoardManager.Instance;
            if (board == null)
            {
                return 0.0f;
            }
            float distance = 0.0f;
            Vector3 previous = _self.MicroUnitBehavior.transform.position;
            foreach (Vector2Int coordinate in _self.Status.MigrationPath)
            {
                HexCell cell = board.GetMicroPhaseHexCell(coordinate.x, coordinate.y);
                if (cell == null)
                {
                    break;
                }
                Vector3 position = cell.transform.position;
                distance += Vector3.ProjectOnPlane(position - previous, Vector3.up).magnitude;
                previous = position;
            }
            return distance;
        }

        /// <summary>
        /// 設置指示の到着時にだけ罠入力を生成し、成功後は攻撃兵装へ戻します。
        /// </summary>
        private bool TryApplyTrapPlacement(ref UnitInputState state, AiWorldSnapshot snapshot)
        {
            if (_tacticalDirective == null || !_tacticalDirective.HasTrapPlacement ||
                _tacticalDirective.SuppressWeaponUse)
            {
                return false;
            }

            _trapRetryTimer -= Time.deltaTime;
            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }

            List<AiWeaponProfile> weapons = _tacticalDirective.TrapIsMain ? _mainWeapons : _subWeapons;
            AiWeaponProfile weapon = weapons?.Find(candidate => candidate.Slot == _tacticalDirective.TrapSlot &&
                AiId.Equals(candidate.WeaponDefinitionId, _tacticalDirective.TrapWeaponDefinitionId));
            if (weapon?.RuntimePranam is not TrapperBase trap)
            {
                CompleteTrapPlacement();
                return false;
            }

            if (trap.IsPlacementPending)
            {
                state.IsStopping = true;
                state.IsWalking = false;
                ApplyReleases(ref state, false, false);
                return true;
            }

            if (_trapPlacementIssued)
            {
                if (trap.PlacementCount > _trapPlacementCountBeforeRequest)
                {
                    CompleteTrapPlacement();
                    return false;
                }

                _trapPlacementIssued = false;
                _trapRetryTimer = 0.5f;
            }

            MicroUnitBehavior micro = _self.GetMicroUnitBehavior();
            if (weapon.Data is TrapperPranamData trapData &&
                (!_self.GetUnitStatus().CanAffordProactiveness(trapData.ActionPointCost) ||
                _self.GetUnitStatus().CurrentHealth - trapData.PranaCost < _self.GetUnitStatus().MaxHealth * 0.15f))
            {
                CompleteTrapPlacement();
                return false;
            }

            if (micro == null || micro.GetCurrentCoordinate() != _tacticalDirective.TrapCoordinate ||
                _trapRetryTimer > 0.0f || _reactionTimer > 0.0f || micro.IsMovementLocked || !trap.CanPlaceTrap())
            {
                return false;
            }

            if (!_trapPlanner.IsPlacementUseful(_self, snapshot, weapon, _hasAttackOpportunity))
            {
                CompleteTrapPlacement();
                return false;
            }

            if (!AiSlotSwitcher.TrySelect(_self, weapon.IsMain, weapon.Slot))
            {
                return false;
            }

            if (weapon.IsMain)
            {
                _selectedMain = weapon;
            }
            else
            {
                _selectedSub = weapon;
            }

            ApplyReleases(ref state, false, false);
            state.IsPrimaryPressed = weapon.IsMain;
            state.IsSecondaryPressed = !weapon.IsMain;
            state.IsStopping = true;
            state.IsWalking = false;
            _isReadyForCoordinatedStrike = false;
            _trapPlacementCountBeforeRequest = trap.PlacementCount;
            _trapPlacementIssued = true;
            return true;
        }

        /// <summary>
        /// 設置成功または計画失効後に通常の交戦判断を再開します。
        /// </summary>
        private void CompleteTrapPlacement()
        {
            _tacticalDirective.HasTrapPlacement = false;
            _tacticalDirective.UseCombatRange = true;
            _trapPlacementIssued = false;
            _weaponDecisionTimer = 0.0f;
            SetTeamTask(AiTeamTaskIds.EngagePrimary);
        }

        /// <summary>
        /// 観測済みの接近弾と外部からの被弾に基づいて攻防方針を更新します。
        /// </summary>
        private void UpdateSurvivalStance(bool canAttack, float deltaTime)
        {
            int imminentThreatCount = 0;
            _threatDirectionCount = 0;
            if (_attackPrediction == null)
            {
                _attackPrediction = _self.GetMicroUnitBehavior()?.GetAttackPrediction();
            }

            if (_attackPrediction != null)
            {
                foreach (AttackPrediction.ThreatCluster cluster in _attackPrediction.CurrentClusters)
                {
                    if (cluster.NearestTimeToImpact <= 1.5f)
                    {
                        imminentThreatCount += cluster.Count;
                        _threatDirectionCount++;
                    }
                }
            }

            if (Time.time >= _threatMemoryUntil)
            {
                _recentThreatCount = 0;
                _recentThreatDirectionCount = 0;
            }

            if (imminentThreatCount > 0)
            {
                _threatMemoryUntil = Time.time + 0.4f;
                _recentThreatCount = Mathf.Max(_recentThreatCount, imminentThreatCount);
                _recentThreatDirectionCount = Mathf.Max(_recentThreatDirectionCount, _threatDirectionCount);
            }

            imminentThreatCount = Mathf.Max(imminentThreatCount, _recentThreatCount);
            _threatDirectionCount = Mathf.Max(_threatDirectionCount, _recentThreatDirectionCount);
            bool recentlyHit = Time.time - _self.LastIncomingDamageTime <= 1.5f;
            if (canAttack || imminentThreatCount > 0 || recentlyHit)
            {
                _engagementUntil = Time.time + k_EngagementContinuationSeconds;
            }

            bool engaged = Time.time < _engagementUntil;
            UpdatePostCombatStealth(engaged);
            _combatSeconds = engaged ? _combatSeconds + Mathf.Max(0.0f, deltaTime) : 0.0f;
            UnitStatus status = _self.GetUnitStatus();
            AiCombatStance stance = AiSurvivalPolicy.Evaluate(
                engaged, canAttack, imminentThreatCount, _threatDirectionCount, recentlyHit,
                status.CurrentHealth / Mathf.Max(1.0f, status.MaxHealth),
                _combatSeconds + (_self.PlayerId % 7) * 0.37f);
            if (stance != _combatStance)
            {
                _combatStance = stance;
                _weaponDecisionTimer = 0.0f;
            }

        }

        /// <summary>
        /// 交戦終了の遷移時だけ抽選し、索敵中の再抽選や周期的な解除を防ぎます。
        /// </summary>
        private void UpdatePostCombatStealth(bool isEngaged)
        {
            if (_wasEngaged && !isEngaged)
            {
                _useStealthOutsideCombat = AiSurvivalPolicy.ShouldUseStealthAfterCombat(UnityEngine.Random.value);
                _weaponDecisionTimer = 0.0f;
            }

            _wasEngaged = isEngaged;
        }

        /// <summary>
        /// 攻撃または両側防御の実行時にオブスクラの自動再発動を抑止します。
        /// </summary>
        private static void SetStealthActivation(IReadOnlyList<AiWeaponProfile> weapons, bool allowed)
        {
            if (weapons == null)
            {
                return;
            }

            foreach (AiWeaponProfile weapon in weapons)
            {
                if (weapon?.RuntimePranam is Obscura obscura)
                {
                    obscura.SetAutomaticActivationAllowed(allowed);
                }
            }
        }

        /// <summary>
        /// 攻撃候補を現在の隠密・片側防御・両側防御に合わせて組み合わせます。
        /// </summary>
        private void ApplySurvivalCandidates(
            ref AiWeaponProfile main, ref AiWeaponProfile sub, ref float mainUtility, ref float subUtility)
        {
            if (_combatStance == AiCombatStance.Conceal)
            {
                ApplyConcealmentCandidates(ref main, ref sub);
                return;
            }

            UnitStatus status = _self.GetUnitStatus();
            AiWeaponProfile mainDefense = _weaponSelector.SelectDefense(
                _mainWeapons, status.CurrentHealth, status.Proactiveness, _threatDirectionCount);
            AiWeaponProfile subDefense = _weaponSelector.SelectDefense(
                _subWeapons, status.CurrentHealth, status.Proactiveness, _threatDirectionCount);
            if (_combatStance == AiCombatStance.DoubleDefense && mainDefense != null && subDefense != null &&
                mainDefense.RequiredActionPointCost + subDefense.RequiredActionPointCost <= status.Proactiveness &&
                mainDefense.PranaCost + subDefense.PranaCost < status.CurrentHealth)
            {
                main = mainDefense;
                sub = subDefense;
            }
            else if (_combatStance != AiCombatStance.DoubleAttack)
            {
                bool defendMain = mainDefense != null && (subDefense == null || main == null ||
                    (sub != null && subUtility > mainUtility));
                if (defendMain)
                {
                    main = mainDefense;
                }
                else if (subDefense != null)
                {
                    sub = subDefense;
                }
            }

            main ??= _weaponSelector.SelectNonCombatSlot(_mainWeapons, false);
            sub ??= _weaponSelector.SelectNonCombatSlot(_subWeapons, false);
        }

        /// <summary>
        /// オブスクラと待機スロットを組み合わせ、移動中の隠密を維持します。
        /// </summary>
        private void ApplyConcealmentCandidates(ref AiWeaponProfile main, ref AiWeaponProfile sub)
        {
            AiWeaponProfile subStealth = _weaponSelector.SelectNonCombatSlot(_subWeapons, true);
            bool subHasStealth = subStealth?.RuntimePranam is Obscura;
            main = _weaponSelector.SelectNonCombatSlot(_mainWeapons, !subHasStealth) ?? main;
            sub = subStealth ?? sub;
        }

        /// <summary>
        /// 初動と交戦終了時の抽選結果に従い、交戦中は攻撃用スロットを維持します。
        /// </summary>
        private void PrepareStealthCandidates(ref AiWeaponProfile main, ref AiWeaponProfile sub, bool attackReady)
        {
            if (IsAccelerating)
            {
                _shouldMaintainStealth = false;
                SetStealthActivation(_mainWeapons, false);
                SetStealthActivation(_subWeapons, false);
                return;
            }
            bool hasStealth = _weaponSelector.SelectNonCombatSlot(_mainWeapons, true)?.RuntimePranam is Obscura ||
                _weaponSelector.SelectNonCombatSlot(_subWeapons, true)?.RuntimePranam is Obscura;
            if (hasStealth && IsAltitudeApproach())
            {
                _altitudeAmbushUntil = Time.time + 3.0f;
            }
            bool altitudeAmbush = Time.time < _altitudeAmbushUntil && !attackReady;
            _shouldMaintainStealth = (hasStealth && (Time.time < _decoyConcealUntil || altitudeAmbush)) || AiSurvivalPolicy.ShouldMaintainStealth(
                hasStealth && _useStealthOutsideCombat,
                attackReady || Time.time < _engagementUntil ||
                    AiSurvivalPolicy.ShouldRemainRevealed(Time.time - _self.LastAttackTime),
                _combatStance == AiCombatStance.DoubleDefense);
            SetStealthActivation(_mainWeapons, _shouldMaintainStealth);
            SetStealthActivation(_subWeapons, _shouldMaintainStealth);
            if (_shouldMaintainStealth)
            {
                ApplyConcealmentCandidates(ref main, ref sub);
            }
        }

        /// <summary>
        /// アルトゥスを装備し、現在より高い建物へ向かう指定済み経路を移動しているか確認します。
        /// </summary>
        private bool IsAltitudeApproach()
        {
            BoardManager board = BoardManager.Instance;
            Vector2Int current = _self.MicroUnitBehavior.GetCurrentCoordinate();
            HexCell origin = board != null ? board.GetMicroPhaseHexCell(current.x, current.y) : null;
            if (origin == null || _self.MaximumClimbStep <= _self.NormalMaximumClimbStep)
            {
                return false;
            }
            foreach (Vector2Int coordinate in _self.Status.MigrationPath)
            {
                HexCell cell = board.GetMicroPhaseHexCell(coordinate.x, coordinate.y);
                if (cell != null && cell.GetFloor() > origin.GetFloor())
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 武装の自動更新を待たず、選択済みのオブスクラを発動します。
        /// </summary>
        private static void ActivateSelectedStealth(AiWeaponProfile weapon)
        {
            if (weapon?.RuntimePranam is Obscura obscura && obscura.isActiveAndEnabled)
            {
                obscura.UsePranam();
            }
        }

        /// <summary>
        /// 照準、反応時間、使用コスト、硬直、射撃間隔が発射可能か確認します。
        /// </summary>
        private bool IsAttackReadyToReveal(
            AiWeaponProfile weapon, bool isMain, float distance,
            AiWeaponSelectionContext context, AiPublicUnitState targetState)
        {
            if (context == null || _target == null || _reactionTimer > 0.0f ||
                (_tacticalDirective != null && _tacticalDirective.SuppressWeaponUse) ||
                !CanUseWeapon(weapon, distance, targetState, context.IsDirectlyVisible))
            {
                return false;
            }

            MicroUnitBehavior micro = _self.GetMicroUnitBehavior();
            Transform origin = weapon.RuntimePranam != null ? weapon.RuntimePranam.transform :
                (isMain ? micro.GetMainPranamTransform() : micro.GetSubPranamTransform());
            bool aligned = IsWeaponAimAligned(weapon, GetSignedMapAngleToTarget(origin));
            if (_teamTaskId == AiTeamTaskIds.CoordinatedStrike && aligned)
            {
                _isReadyForCoordinatedStrike = true;
                if (!_isCoordinatedFireAuthorized)
                {
                    return false;
                }
            }

            PranamManager manager = micro.GetComponentInChildren<PranamManager>(true);
            PranamBehavior behavior = isMain ? manager?.MainPranamBehavior : manager?.SubPranamBehavior;
            float exitCost = GetActiveStealthExitCost(_mainWeapons) + GetActiveStealthExitCost(_subWeapons);
            return aligned && behavior != null && !behavior.IsRecovering &&
                _self.GetUnitStatus().CurrentHealth >= weapon.PranaCost + exitCost &&
                (RequiresHoldInput(weapon) || (isMain ? _mainFireTimer : _subFireTimer) <= 0.0f);
        }

        /// <summary>
        /// 発射直前の資源確認用に、発動中のオブスクラの解除コストを取得します。
        /// </summary>
        private static float GetActiveStealthExitCost(IReadOnlyList<AiWeaponProfile> weapons)
        {
            float cost = 0.0f;
            if (weapons != null)
            {
                foreach (AiWeaponProfile weapon in weapons)
                {
                    if (weapon?.RuntimePranam is Obscura obscura && obscura.IsStealthActive)
                    {
                        cost += weapon.PranaCost;
                    }
                }
            }

            return cost;
        }

        /// <summary>
        /// 手動防御は敵の照準合わせや反応待ちに依存せず入力します。
        /// 自動防御はスロットの選択だけで動作します。
        /// </summary>
        private bool CanUseDefense(AiWeaponProfile weapon)
        {
            return !_shouldMaintainStealth && _combatStance != AiCombatStance.Conceal && weapon != null && weapon.IsUsable &&
                weapon.UseMode == AiWeaponUseMode.Defense && weapon.RuntimePranam != null &&
                weapon.RuntimePranam.RequiresInput && !_self.IsStealthActive &&
                weapon.PranaCost < _self.GetUnitStatus().CurrentHealth &&
                weapon.RequiredActionPointCost <= _self.GetUnitStatus().Proactiveness;
        }

        /// <summary>
        /// 狙撃武器の所有側へ視点を合わせ、Sub側でも照準を開始できるようにします。
        /// </summary>
        private void ApplyAttackPerspective(ref UnitInputState state, MicroUnitBehavior micro, float distance)
        {
            bool mainSniper = IsSniperWithinRange(_selectedMain, distance);
            bool subSniper = IsSniperWithinRange(_selectedSub, distance);
            bool shouldUseMain = mainSniper || !subSniper;
            if (IsAccelerating)
            {
                shouldUseMain = !_accelerationSource.IsMain;
            }

            if (!mainSniper && !subSniper && _selectedMain == null && _selectedSub != null)
            {
                shouldUseMain = false;
            }

            state.ShouldSwitchPerspective = micro.IsMainPranamPerspective != shouldUseMain;
            if (_shouldMaintainStealth)
            {
                state.ShouldSwitchPerspective = micro.IsMainPranamPerspective != _concealedPerspectiveMain;
            }
        }

        /// <summary>
        /// 選択した武器が射程内の狙撃武器か判定します。
        /// </summary>
        private bool IsSniperWithinRange(AiWeaponProfile weapon, float distance)
        {
            return weapon != null && weapon.IsUsable &&
                AiId.Equals(weapon.WeaponRoleId, AiRoleIds.Sniper) &&
                _self.GetUnitStatus().CanAffordProactiveness(weapon.RequiredActionPointCost) &&
                _self.GetUnitStatus().CurrentHealth >= weapon.PranaCost &&
                distance >= weapon.MinimumRange && distance <= weapon.MaximumRange;
        }

        /// <summary>
        /// 高低差のある敵にもカメラを向けるため、現在視線からの仰角差を求めます。
        /// </summary>
        private float GetCameraPitchAngleToTarget(MicroUnitBehavior micro)
        {
            Camera camera = micro.GetCamera();
            MicroUnitBehavior targetMicro = _target.GetMicroUnitBehavior();

            if (camera == null || targetMicro == null)
            {
                return 0.0f;
            }

            Camera targetCamera = targetMicro.GetCamera();
            Vector3 targetPosition = targetCamera != null ? targetCamera.transform.position :
                targetMicro.transform.position + Vector3.up * 1.5f;
            Vector3 direction = targetPosition - camera.transform.position;
            float horizontalDistance = new Vector2(direction.x, direction.z).magnitude;
            float targetElevation = Mathf.Atan2(direction.y, horizontalDistance) * Mathf.Rad2Deg;
            Vector3 forward = camera.transform.forward;
            float currentElevation = Mathf.Atan2(forward.y, new Vector2(forward.x, forward.z).magnitude) * Mathf.Rad2Deg;

            return targetElevation - currentElevation;
        }

        /// <summary>
        /// ロール定義の移動率を基に，通常移動・警戒移動・短時間停止を
        /// 決定論的に切り替えます。
        /// </summary>
        private void UpdateMovementPace(float deltaTime)
        {
            _movementPaceTimer -= Mathf.Max(0.0f, deltaTime);

            if (_movementPaceTimer > 0.0f)
            {
                return;
            }

            AiRoleProfile profile = RoleProfile;
            float movementDutyRatio = profile != null ? profile.MovementDutyRatio : 0.88f;
            float stopChance = Mathf.Clamp01(1.0f - movementDutyRatio);
            float cautionChance = Mathf.Lerp(0.42f, 0.18f, movementDutyRatio);
            float selection = SampleMovement01(11);
            float durationSample = SampleMovement01(12);
            float remainingTime = HUDManager.Instance?.PhaseRemainingSeconds ?? 0.0f;
            bool canPaceRoute = (_hasAttackOpportunity || IsFollowingReserveRoute) && _self.Status.HasMigrationPath &&
                _self.MicroUnitBehavior != null && remainingTime > 0.0f;
            float remainingDistance = canPaceRoute ? GetRemainingRouteDistance() : 0.0f;
            bool shouldPaceRoute = canPaceRoute && remainingDistance < _self.Status.MoveSpeed * remainingTime * 0.6f;
            if (IsFollowingReserveRoute && canPaceRoute && _self.Status.WalkMoveSpeed > 0.0f)
            {
                float walkDuty = remainingDistance / (_self.Status.WalkMoveSpeed * remainingTime);
                stopChance = Mathf.Max(stopChance, Mathf.Clamp(1.0f - walkDuty, 0.0f, 0.75f));
            }

            if (selection < stopChance)
            {
                _movementPace = MovementPace.ShortHold;
                float maximumStopDuration = Mathf.Lerp(2.20f, 0.35f, movementDutyRatio);

                _movementPaceTimer = Mathf.Lerp(0.15f, maximumStopDuration, durationSample);
            }
            else if (selection < stopChance + cautionChance || shouldPaceRoute)
            {
                _movementPace = MovementPace.Caution;
                _movementPaceTimer = Mathf.Lerp(0.65f, 1.60f, durationSample);
            }
            else
            {
                _movementPace = MovementPace.Cruise;
                _movementPaceTimer = Mathf.Lerp(1.75f, 4.50f, durationSample);
            }

            _movementDecisionSequence++;
        }

        private bool IsFollowingReserveRoute => _self.Status.HasMigrationPath &&
            _self.Status.MigrationPath.Count <= _reserveRouteSteps;

        private bool IsWaitingAtTrap => _tacticalDirective?.HasTrapPlacement == true &&
            _self.MicroUnitBehavior != null &&
            _self.MicroUnitBehavior.GetCurrentCoordinate() == _tacticalDirective.TrapCoordinate;

        /// <summary>
        /// 移動速度の強弱を既存の停止・歩行入力へ変換します。
        /// 通常攻撃中もこの入力は維持されます。
        /// </summary>
        private void ApplyMovementPace(ref UnitInputState state)
        {
            if (_isHoldingPlannedSniperPosition || (_self != null && _self.IsGravityRestrained))
            {
                state.IsStopping = true;
                state.IsWalking = false;
                return;
            }
            if (IsAccelerating || Time.time < _evasionUntil || _isRelocatingSniper)
            {
                state.IsStopping = false;
                state.IsWalking = false;
                return;
            }

            if (IsWaitingAtTrap)
            {
                state.IsStopping = true;
                state.IsWalking = false;
                return;
            }

            bool followsTacticalRoute = !IsFollowingReserveRoute;
            bool needsTrapMovement = _tacticalDirective?.HasTrapPlacement == true ||
                (_tacticalDirective?.HasTrapReturn == true && followsTacticalRoute);
            if (needsTrapMovement || (followsTacticalRoute && AiCombatDecisionPolicy.ShouldKeepMoving(
                _hasAttackOpportunity, _tacticalDirective?.ForceReposition == true,
                _tacticalDirective?.SuppressWeaponUse == true)))
            {
                state.IsStopping = false;
                state.IsWalking = false;

                return;
            }

            state.IsStopping = _movementPace == MovementPace.ShortHold;
            state.IsWalking = !state.IsStopping &&
                (_movementPace == MovementPace.Caution || (IsFollowingReserveRoute && !_hasAttackOpportunity));
        }

        /// <summary>
        /// 高硬直武器、または停止を重視するロールは、
        /// 攻撃機会を得た時点から照準のために停止します。
        /// </summary>
        private void ApplyStationaryAttackHold(ref UnitInputState state, bool canMainFire, bool canSubFire)
        {
            if (IsAccelerating || Time.time < _evasionUntil || _isRelocatingSniper)
            {
                return;
            }
            if (_tacticalDirective != null && (_tacticalDirective.HasTrapPlacement ||
                (_tacticalDirective.HasTrapReturn && _self.GetMicroUnitBehavior() != null &&
                _self.GetMicroUnitBehavior().GetCurrentCoordinate() != _tacticalDirective.TrapReturnCoordinate)))
            {
                return;
            }

            if (_tacticalDirective != null && (_tacticalDirective.SuppressWeaponUse || _tacticalDirective.ForceReposition))
            {
                return;
            }

            bool mainRequiresHold = canMainFire && RequiresStationaryAttack(_selectedMain);
            bool subRequiresHold = canSubFire && RequiresStationaryAttack(_selectedSub);

            if (!mainRequiresHold && !subRequiresHold)
            {
                return;
            }

            state.IsStopping = true;
            state.IsWalking = false;
        }

        private bool RequiresStationaryAttack(AiWeaponProfile weapon)
        {
            if (weapon?.Data is GunnerPranamData or ShooterPranamData)
            {
                return false;
            }

            if (weapon?.Data is SniperPranamData || weapon?.HasAbilityTag(AiAbilityTags.HighCommitment) == true)
            {
                return true;
            }

            AiRoleProfile profile = RoleProfile;

            return profile != null && profile.MovementDutyRatio < 0.70f;
        }

        /// <summary>
        /// 移動中の銃撃・射出では、短時間停止の代わりに歩きながら撃ちます。
        /// </summary>
        private void ApplyMobileAttackMovement(ref UnitInputState state, bool canMainFire, bool canSubFire)
        {
            if (!state.IsStopping || IsWaitingAtTrap || _self.IsGravityRestrained || !_self.Status.HasMigrationPath ||
                !((canMainFire && _selectedMain?.Data is GunnerPranamData or ShooterPranamData) ||
                  (canSubFire && _selectedSub?.Data is GunnerPranamData or ShooterPranamData)))
            {
                return;
            }

            state.IsStopping = false;
            state.IsWalking = true;
        }

        /// <summary>
        /// 同じ位置から2回狙撃した後は、マクロで決めた経路を先に進みます。
        /// </summary>
        private bool ShouldFollowSniperRelocationRoute(MicroUnitBehavior micro)
        {
            return _self.Status.HasMigrationPath &&
                _self.SniperShotCount >= AiCombatDecisionPolicy.k_SniperShotsBeforeRelocation &&
                _self.SniperFiringCell is Vector2Int firingCell &&
                BoardTrapRegistry.GetHexDistance(firingCell, micro.GetCurrentCoordinate()) <
                    AiCombatDecisionPolicy.k_SniperRelocationDistance;
        }

        /// <summary>
        /// 狙撃位置で一発を試み、発射した時点または待機の上限で次の位置へ進みます。
        /// </summary>
        private bool UpdatePlannedSniperPosition(MicroUnitBehavior micro, out bool shouldHold)
        {
            shouldHold = false;
            Vector2Int current = micro.GetCurrentCoordinate();
            while (_nextSniperPositionIndex < _plannedSniperPositions.Count)
            {
                Vector2Int position = _plannedSniperPositions[_nextSniperPositionIndex];
                if (current == position)
                {
                    int shotsAtPosition = _self.SniperFiringCell == position ? _self.SniperShotCount : 0;
                    if (_sniperPositionHoldUntil <= 0.0f)
                    {
                        _sniperPositionHoldUntil = Time.time + k_SniperPositionHoldSeconds;
                        _sniperShotsBeforeHold = shotsAtPosition;
                    }

                    if (shotsAtPosition <= _sniperShotsBeforeHold && Time.time < _sniperPositionHoldUntil)
                    {
                        shouldHold = true;
                        return true;
                    }
                }
                else
                {
                    foreach (Vector2Int remainingCell in _self.Status.MigrationPath)
                    {
                        if (remainingCell == position)
                        {
                            return true;
                        }
                    }
                }

                _nextSniperPositionIndex++;
                _sniperPositionHoldUntil = 0.0f;
            }

            return false;
        }

        private float SampleMovement01(int channel)
        {
            float signedValue = SampleSigned(
                _self != null ? _self.PlayerId : 0,
                _microSequence,
                _movementDecisionSequence,
                channel);

            return Mathf.Clamp01(signedValue * 0.5f + 0.5f);
        }

        private void RebuildWeaponProfiles()
        {
            if (_self == null || _self.GetTacticalMapUnitBehavior() == null)
            {
                return;
            }

            Vector2Int coordinate = _self.GetTacticalMapUnitBehavior().GetCurrentCoordinate();
            float spacing = 1.0f;

            try
            {
                spacing = new AiBoardAdapter().GetCellSpacing(coordinate);
            }
            catch
            {
                spacing = 1.0f;
            }

            _mainWeapons = _weaponSelector.BuildProfiles(_self, true, spacing);
            _subWeapons = _weaponSelector.BuildProfiles(_self, false, spacing);
        }

        private void SelectWeapons(
            float distance, AiWeaponSelectionContext selectionContext, AiPublicUnitState targetState = null)
        {
            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }

            if (_self == null || _self.GetUnitStatus() == null)
            {
                return;
            }

            float currentPrana = _self.GetUnitStatus().CurrentHealth;
            float maximumPrana = _self.GetUnitStatus().MaxHealth;
            string roleId = RoleId;

            _selectedMainUtility = _selectedMain != null ? _weaponSelector.Evaluate(
                roleId,
                _selectedMain,
                distance,
                currentPrana,
                maximumPrana,
                selectionContext) : float.NegativeInfinity;
            _selectedSubUtility = _selectedSub != null ? _weaponSelector.Evaluate(
                roleId,
                _selectedSub,
                distance,
                currentPrana,
                maximumPrana,
                selectionContext) : float.NegativeInfinity;
            _selectedMainUtility -= AiCombatDecisionPolicy.EvaluateWeaponRepetitionPenalty(_mainAttackSeconds);
            _selectedSubUtility -= AiCombatDecisionPolicy.EvaluateWeaponRepetitionPenalty(_subAttackSeconds);
            AiWeaponProfile mainCandidate = _weaponSelector.SelectBest(
                roleId,
                _mainWeapons,
                distance,
                currentPrana,
                maximumPrana,
                selectionContext,
                out float mainUtility,
                _selectedMain != null ? _selectedMain.Slot : -1,
                _mainAttackSeconds,
                _self.GetUnitStatus().Proactiveness);
            AiWeaponProfile subCandidate = _weaponSelector.SelectBest(
                roleId,
                _subWeapons,
                distance,
                currentPrana,
                maximumPrana,
                selectionContext,
                out float subUtility,
                _selectedSub != null ? _selectedSub.Slot : -1,
                _subAttackSeconds,
                _self.GetUnitStatus().Proactiveness);

            ApplySurvivalCandidates(ref mainCandidate, ref subCandidate, ref mainUtility, ref subUtility);
            _isReadyForCoordinatedStrike = false;
            _concealedPerspectiveMain = IsSniperWithinRange(mainCandidate, distance) ||
                !IsSniperWithinRange(subCandidate, distance);
            bool attackReady = IsAttackReadyToReveal(mainCandidate, true, distance, selectionContext, targetState) ||
                IsAttackReadyToReveal(subCandidate, false, distance, selectionContext, targetState);
            attackReady &= _self.GetMicroUnitBehavior() != null &&
                _self.GetMicroUnitBehavior().IsMainPranamPerspective == _concealedPerspectiveMain;
            if (attackReady)
            {
                _lastReadyAttackTime = Time.time;
            }

            bool attackAuthorized = _reactionTimer <= 0.0f &&
                (_tacticalDirective == null || !_tacticalDirective.SuppressWeaponUse) &&
                (_teamTaskId != AiTeamTaskIds.CoordinatedStrike || _isCoordinatedFireAuthorized);
            bool canContinueAttack = AiSurvivalPolicy.CanContinueAttack(
                !_shouldMaintainStealth && !_self.IsStealthActive,
                CanUseWeapon(mainCandidate, distance, targetState, selectionContext?.IsDirectlyVisible == true) ||
                    CanUseWeapon(subCandidate, distance, targetState, selectionContext?.IsDirectlyVisible == true),
                attackAuthorized,
                Time.time - _lastReadyAttackTime);
            PrepareStealthCandidates(ref mainCandidate, ref subCandidate, attackReady || canContinueAttack);
            if (IsAccelerating)
            {
                List<AiWeaponProfile> opposite = _accelerationSource.IsMain ? _subWeapons : _mainWeapons;
                List<AiWeaponProfile> mobile = opposite?.FindAll(IsMobileAttack);
                AiWeaponProfile attack = _weaponSelector.SelectBest(roleId, mobile, distance, currentPrana, maximumPrana,
                    selectionContext, out float utility, availableActionPoints: _self.Status.Proactiveness);
                if (_accelerationSource.IsMain)
                {
                    mainCandidate = _accelerationSource;
                    mainUtility = float.PositiveInfinity;
                    subCandidate = attack ?? subCandidate;
                    subUtility = attack != null ? utility : subUtility;
                }
                else
                {
                    subCandidate = _accelerationSource;
                    subUtility = float.PositiveInfinity;
                    mainCandidate = attack ?? mainCandidate;
                    mainUtility = attack != null ? utility : mainUtility;
                }
            }
            int previousMainSlot = _selectedMain != null ? _selectedMain.Slot : -1;
            int previousSubSlot = _selectedSub != null ? _selectedSub.Slot : -1;

            SelectChannelWeapon(
                true,
                mainCandidate,
                mainUtility,
                distance,
                selectionContext,
                ref _selectedMain,
                ref _selectedMainUtility);
            SelectChannelWeapon(
                false,
                subCandidate,
                subUtility,
                distance,
                selectionContext,
                ref _selectedSub,
                ref _selectedSubUtility);

            if (_selectedMain != null && _selectedMain.Slot != previousMainSlot)
            {
                _mainAttackSeconds = 0.0f;
            }

            if (_selectedSub != null && _selectedSub.Slot != previousSubSlot)
            {
                _subAttackSeconds = 0.0f;
            }

            if (_shouldMaintainStealth)
            {
                ActivateSelectedStealth(_selectedMain);
                ActivateSelectedStealth(_selectedSub);
            }
        }

        /// <remarks>
        /// <para>視認状態または対象の移動状態に対して、候補の兵装種別が</para>
        /// <para>現在兵装より適している場合はUtility差を待たず切り替えます。</para>
        /// <para>これにより、直接視認後もアルクスを保持し続けることを</para>
        /// <para>防止します。</para>
        /// </remarks>
        private void SelectChannelWeapon(
            bool isMain,
            AiWeaponProfile candidate,
            float candidateUtility,
            float distance,
            AiWeaponSelectionContext selectionContext,
            ref AiWeaponProfile selected,
            ref float selectedUtility)
        {
            if (candidate == null)
            {
                return;
            }

            if (selected != null && candidate.Slot == selected.Slot)
            {
                selected = candidate;
                selectedUtility = candidateUtility;

                return;
            }

            if (!candidate.IsUsable || candidate.UseMode != AiWeaponUseMode.Attack ||
                (selected != null && selected.UseMode != AiWeaponUseMode.Attack))
            {
                if (AiSlotSwitcher.TrySelect(_self, isMain, candidate.Slot))
                {
                    selected = candidate;
                    selectedUtility = candidateUtility;
                }

                return;
            }

            bool currentOutOfRange = selected == null || distance < selected.MinimumRange ||
                distance > selected.MaximumRange;
            bool currentInvalid = selected == null || !selected.IsUsable ||
                !_self.GetUnitStatus().CanAffordProactiveness(selected.RequiredActionPointCost) ||
                float.IsNegativeInfinity(
                selectedUtility);
            int candidateSituationPriority = AiWeaponSelector.GetSituationPriority(
                candidate,
                selectionContext);
            int selectedSituationPriority = AiWeaponSelector.GetSituationPriority(selected, selectionContext);
            bool isSituationUpgrade = candidateSituationPriority > selectedSituationPriority;
            bool isSituationDowngrade = candidateSituationPriority < selectedSituationPriority;

            if (!currentInvalid && !currentOutOfRange && isSituationDowngrade)
            {
                return;
            }

            if (!currentInvalid && !currentOutOfRange && !isSituationUpgrade &&
                candidateUtility < selectedUtility +
                k_SwitchUtilityMargin)
            {
                return;
            }

            if (AiSlotSwitcher.TrySelect(_self, isMain, candidate.Slot))
            {
                selected = candidate;
                selectedUtility = candidateUtility;
            }
        }

        private bool CanUseWeapon(
            AiWeaponProfile weapon,
            float distance,
            AiPublicUnitState targetState,
            bool directlyVisible)
        {
            if (weapon == null || !weapon.IsUsable || weapon.UseMode != AiWeaponUseMode.Attack ||
                (_isRelocatingSniper && weapon.Data is SniperPranamData) ||
                (_isHoldingPlannedSniperPosition && weapon.Data is not SniperPranamData) ||
                (_combatStance == AiCombatStance.Conceal && !IsAccelerating) ||
                (IsAccelerating && !IsMobileAttack(weapon)) || targetState == null || distance < weapon.MinimumRange ||
                distance > weapon.MaximumRange)
            {
                return false;
            }

            if (targetState.ContactState == AiContactState.LastKnown ||
                targetState.ContactState == AiContactState.Unknown)
            {
                return false;
            }

            if (Time.time < _evasionUntil &&
                AiReflection.ReadFloat(weapon.Data, 0.0f, "RecoveryTime", "_recoveryTime") > 0.0f)
            {
                return false;
            }

            if (weapon.VisibilityRequirement == AiVisibilityRequirement.DirectVisible && !directlyVisible)
            {
                return false;
            }

            if (weapon.VisibilityRequirement == AiVisibilityRequirement.MapTracked &&
                targetState.ContactState < AiContactState.MapTracked)
            {
                return false;
            }

            float currentPrana = _self.GetUnitStatus().CurrentHealth;

            return currentPrana + 0.001f >= weapon.PranaCost &&
                _self.GetUnitStatus().CanAffordProactiveness(weapon.RequiredActionPointCost) &&
                CanPreserveTacticalResources(weapon) && HasClearFireLane(targetState.Unit, weapon);
        }

        /// <summary>
        /// 攻撃の前に移動用の行動力を確保し、罠戦術では設置と帰路の予算も残します。
        /// </summary>
        private bool CanPreserveTacticalResources(AiWeaponProfile attack, AiWeaponProfile secondary = null)
        {
            bool needsPlacement = _tacticalDirective != null && _tacticalDirective.HasTrapPlacement;
            bool needsReturn = _tacticalDirective != null && _tacticalDirective.HasTrapReturn && !IsFollowingReserveRoute &&
                _self.GetMicroUnitBehavior() != null &&
                _self.GetMicroUnitBehavior().GetCurrentCoordinate() != _tacticalDirective.TrapReturnCoordinate;
            UnitStatus status = _self.GetUnitStatus();
            int attackCost = attack.RequiredActionPointCost + (secondary?.RequiredActionPointCost ?? 0);
            int reservedSniperShots = _plannedSniperPositions.Count - _nextSniperPositionIndex;
            if (_isHoldingPlannedSniperPosition && (attack.Data is SniperPranamData || secondary?.Data is SniperPranamData))
            {
                reservedSniperShots--;
            }

            attackCost += Mathf.Max(0, reservedSniperShots) * _plannedSniperActionPointCost;
            int tacticalMoves = Mathf.Max(0, status.MigrationPath.Count - _reserveRouteSteps);
            if (!needsPlacement && !needsReturn)
            {
                int remainingMoves = Mathf.Max(0, tacticalMoves - (status.IsMovable ? 1 : 0));
                int reserveSteps = remainingMoves;
                if ((attack.Data is SniperPranamData || secondary?.Data is SniperPranamData) &&
                    UnitManager.Instance?.IsAIMoveEnabled(_self.PlayerId) == true)
                {
                    reserveSteps = Mathf.Max(reserveSteps, AiMacroPlanner.k_ReservedRepositionSteps);
                }

                int moveReserve = reserveSteps * status.MoveProactivenessCost;
                int maxReserve = Mathf.Max(0, status.ActionPoint - attackCost);
                return status.CanAffordProactiveness(attackCost + Mathf.Min(moveReserve, maxReserve));
            }

            List<AiWeaponProfile> weapons = _tacticalDirective.TrapIsMain ? _mainWeapons : _subWeapons;
            AiWeaponProfile trap = weapons?.Find(candidate => candidate.Slot == _tacticalDirective.TrapSlot);
            TrapperPranamData data = trap?.Data as TrapperPranamData;
            int reservedCost = (needsPlacement && data != null ? data.ActionPointCost : 0) +
                tacticalMoves * status.MoveProactivenessCost;
            float reservedPrana = needsPlacement && data != null ? data.PranaCost : 0.0f;
            return status.CanAffordProactiveness(reservedCost + attackCost) &&
                status.CurrentHealth - attack.PranaCost - (secondary?.PranaCost ?? 0.0f) - reservedPrana >=
                    status.MaxHealth * 0.15f;
        }

        private void ApplyMainFire(ref UnitInputState state, bool canFire)
        {
            bool shouldHold = canFire && RequiresHoldInput(_selectedMain);

            state.IsPrimaryHeld = shouldHold;

            if (canFire && !shouldHold && _mainFireTimer <= 0.0f)
            {
                state.IsPrimaryPressed = true;
                _mainFireTimer = k_MainFireInterval * _difficulty.FireIntervalMultiplier;
            }

            state.IsPrimaryReleased = _wasMainHolding && !shouldHold;
            _wasMainHolding = shouldHold;
        }

        private void ApplySubFire(ref UnitInputState state, bool canFire)
        {
            bool shouldHold = canFire && RequiresHoldInput(_selectedSub);

            state.IsSecondaryHeld = shouldHold;

            if (canFire && !shouldHold && _subFireTimer <= 0.0f)
            {
                state.IsSecondaryPressed = true;
                _subFireTimer = k_SubFireInterval * _difficulty.FireIntervalMultiplier;
            }

            state.IsSecondaryReleased = _wasSubHolding && !shouldHold;
            _wasSubHolding = shouldHold;
        }

        /// <summary>
        /// AIが継続入力を送る必要がある兵装か判定します。
        /// UsesHoldの設定ミスだけで単発兵装へHeld入力を送らないよう、
        /// RapidFireタグとの両方を必須にします。
        /// </summary>
        private static bool RequiresHoldInput(AiWeaponProfile weapon)
        {
            return weapon != null && weapon.UsesHold && weapon.HasAbilityTag(AiAbilityTags.RapidFire);
        }

        private void ApplyReleases(ref UnitInputState state, bool mainHolding, bool subHolding)
        {
            state.IsPrimaryReleased = _wasMainHolding && !mainHolding;
            state.IsSecondaryReleased = _wasSubHolding && !subHolding;
            _wasMainHolding = mainHolding;
            _wasSubHolding = subHolding;
        }

        /// <remarks>
        /// <para>連携攻撃でも担当対象を攻撃できない場合は、射撃可能な敵を優先します。</para>
        /// <para>一時的に見失った場合も、再観測時には担当対象へ復帰します。</para>
        /// <para>標的が見つからない場合も、難易度の判断間隔で再走査します。</para>
        /// <para>有望でない候補は射線判定を省き、同点はIDで安定させます。</para>
        /// <para>遮蔽中の担当敵をMapTrackedだけで固定せず、現在視認できて</para>
        /// <para>射程内にいる敵へ切り替えます。</para>
        /// </remarks>
        private UnitBehavior ResolveValidTarget(UnitBehavior current, AiWorldSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return null;
            }

            AiPublicUnitState currentState = current != null ? snapshot.FindEnemy(current.PlayerId) : null;
            bool isCurrentValid = currentState != null && currentState.IsAlive && currentState.Unit != null &&
                currentState.ContactState >= AiContactState.MapTracked;

            if (_targetDecisionTimer > 0.0f)
            {
                return isCurrentValid ? currentState.Unit : null;
            }

            _targetDecisionTimer = Mathf.Max(0.05f, _difficulty.DecisionInterval);

            if (_mainWeapons == null || _subWeapons == null)
            {
                RebuildWeaponProfiles();
            }

            AiPublicUnitState bestAttackable = null;
            float bestAttackableUtility = float.NegativeInfinity;
            AiPublicUnitState best = null;
            float bestDistance = float.MaxValue;

            if (!TryGetMapPosition(_self, out Vector3 selfPosition))
            {
                return null;
            }

            float rangeScale = Mathf.Max(
                1.0f,
                Mathf.Max(
                GetMaximumAttackRange(_mainWeapons),
                GetMaximumAttackRange(
                _subWeapons)));

            foreach (AiPublicUnitState enemy in snapshot.Enemies)
            {
                if (enemy == null || !enemy.IsAlive || enemy.Unit == null ||
                    enemy.ContactState < AiContactState.MapTracked)
                {
                    continue;
                }

                Vector3 difference = enemy.MapWorldPosition - selfPosition;

                difference.y = 0.0f;
                float distance = difference.sqrMagnitude;
                float mapDistance = Mathf.Sqrt(distance);
                float utility = AiCombatDecisionPolicy.EvaluateTarget(
                    mapDistance / rangeScale,
                    enemy.EstimatedPranaRatio,
                    enemy.PranaEstimateConfidence,
                    _tacticalDirective != null &&
                    _tacticalDirective.Target != null &&
                    _tacticalDirective.Target.PlayerId == enemy.PlayerId,
                    isCurrentValid &&
                    currentState.PlayerId == enemy.PlayerId);
                utility += AiTrapTacticalPolicy.EvaluateFollowUp(enemy.IsGravityRestrained, enemy.IsStealthSuppressed);
                utility += EvaluateAreaTarget(enemy, snapshot, mapDistance);

                if ((utility > bestAttackableUtility ||
                    (utility == bestAttackableUtility &&
                    bestAttackable != null &&
                    enemy.PlayerId < bestAttackable.PlayerId)) &&
                    CanAttackTargetWithAnyWeapon(
                    enemy,
                    mapDistance))
                {
                    bestAttackableUtility = utility;
                    bestAttackable = enemy;
                }

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = enemy;
                }
            }

            if (bestAttackable != null)
            {
                return bestAttackable.Unit;
            }

            if (isCurrentValid)
            {
                return currentState.Unit;
            }

            return best != null ? best.Unit : null;
        }

        private static float GetMaximumAttackRange(IReadOnlyList<AiWeaponProfile> weapons)
        {
            float range = 0.0f;

            if (weapons == null)
            {
                return range;
            }

            foreach (AiWeaponProfile weapon in weapons)
            {
                if (weapon != null && weapon.IsUsable && weapon.UseMode == AiWeaponUseMode.Attack)
                {
                    range = Mathf.Max(range, weapon.MaximumRange);
                }
            }

            return range;
        }

        /// <summary>
        /// 射程内の範囲攻撃を持つ場合、観測敵が密集している標的を優先します。
        /// </summary>
        private float EvaluateAreaTarget(AiPublicUnitState target, AiWorldSnapshot snapshot, float distance)
        {
            var context = new AiWeaponSelectionContext(target.ContactState, false, target.IsMoving, target.ObservedSpeed)
            {
                ObservedEnemies = snapshot.Enemies,
                TargetPlayerId = target.PlayerId
            };
            float utility = 0.0f;
            bool? directlyVisible = null;
            foreach (List<AiWeaponProfile> weapons in new[] { _mainWeapons, _subWeapons })
            {
                if (weapons == null)
                {
                    continue;
                }
                foreach (AiWeaponProfile weapon in weapons)
                {
                    if (weapon.IsUsable && weapon.UseMode == AiWeaponUseMode.Attack && weapon.AreaRadius > 0.0f &&
                        distance >= weapon.MinimumRange && distance <= weapon.MaximumRange &&
                        _self.GetUnitStatus().CurrentHealth > weapon.PranaCost &&
                        _self.GetUnitStatus().CanAffordProactiveness(weapon.RequiredActionPointCost))
                    {
                        if (weapon.VisibilityRequirement == AiVisibilityRequirement.DirectVisible)
                        {
                            directlyVisible ??= AiVisibilityEvaluator.CanDirectlySee(_self, target.Unit);
                            if (!directlyVisible.Value)
                            {
                                continue;
                            }
                        }

                        utility = Mathf.Max(utility, AiAreaAttackPolicy.Evaluate(weapon, context));
                    }
                }
            }

            return utility;
        }

        /// <summary>
        /// Main/Subのいずれかで対象を現在攻撃できるか判定します。
        /// 距離はMapUnit、直接視認はMicroUnitを使用します。
        /// </summary>
        /// <remarks>
        /// <para>間接攻撃が可能なら視線判定は不要です。</para>
        /// <para>射程外・コスト不足の敵にもPhysics判定を行わないようにします。</para>
        /// </remarks>
        private bool CanAttackTargetWithAnyWeapon(AiPublicUnitState targetState, float mapDistance)
        {
            if (targetState == null || targetState.Unit == null || !targetState.IsAlive ||
                targetState.ContactState < AiContactState.MapTracked ||
                _self == null ||
                _self.GetUnitStatus() == null)
            {
                return false;
            }

            float currentPrana = _self.GetUnitStatus().CurrentHealth;

            if (CanAttackTargetWithWeapons(_mainWeapons, targetState, mapDistance, false, currentPrana) ||
                CanAttackTargetWithWeapons(
                _subWeapons,
                targetState,
                mapDistance,
                false,
                currentPrana))
            {
                return true;
            }

            bool canAttackIfVisible = CanAttackTargetWithWeapons(
                _mainWeapons,
                targetState,
                mapDistance,
                true,
                currentPrana) ||
                CanAttackTargetWithWeapons(
                _subWeapons,
                targetState,
                mapDistance,
                true,
                currentPrana);

            return canAttackIfVisible && AiVisibilityEvaluator.CanDirectlySee(_self, targetState.Unit);
        }

        private bool CanAttackTargetWithWeapons(
            IReadOnlyList<AiWeaponProfile> weapons,
            AiPublicUnitState targetState,
            float mapDistance,
            bool directlyVisible,
            float currentPrana)
        {
            if (weapons == null)
            {
                return false;
            }

            foreach (AiWeaponProfile weapon in weapons)
            {
                if (weapon == null || !weapon.IsUsable || weapon.UseMode != AiWeaponUseMode.Attack ||
                    !_self.GetUnitStatus().CanAffordProactiveness(weapon.RequiredActionPointCost) ||
                    currentPrana +
                    0.001f < weapon.PranaCost ||
                    mapDistance < weapon.MinimumRange ||
                    mapDistance > weapon.MaximumRange)
                {
                    continue;
                }

                if (weapon.VisibilityRequirement == AiVisibilityRequirement.DirectVisible && !directlyVisible)
                {
                    continue;
                }

                if (weapon.VisibilityRequirement == AiVisibilityRequirement.MapTracked &&
                    targetState.ContactState < AiContactState.MapTracked)
                {
                    continue;
                }

                if (HasClearFireLane(targetState.Unit, weapon))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 兵装選択と入力生成の間は短時間だけ射線予測を共有し、実際の発射は発射側で再検査します。
        /// </summary>
        private bool HasClearFireLane(UnitBehavior target, AiWeaponProfile weapon)
        {
            if (target == null)
            {
                return false;
            }

            if (Time.time >= _nextFireLaneRefresh)
            {
                _fireLaneCache.Clear();
                _nextFireLaneRefresh = Time.time + k_FireLaneRefreshInterval;
            }

            var key = (target.PlayerId, weapon);
            if (!_fireLaneCache.TryGetValue(key, out bool clear))
            {
                clear = AiVisibilityEvaluator.HasClearFireLane(_self, target, weapon);
                _fireLaneCache.Add(key, clear);
            }

            return clear;
        }

        private float GetTargetMapDistance()
        {
            if (!TryGetMapPosition(_self, out Vector3 selfPosition) ||
                !TryGetMapPosition(
                _target,
                out Vector3 targetPosition))
            {
                return float.MaxValue;
            }

            Vector2 self = new Vector2(selfPosition.x, selfPosition.z);
            Vector2 target = new Vector2(targetPosition.x, targetPosition.z);

            return Vector2.Distance(self, target);
        }

        private float GetSignedMapAngleToTarget(Transform triggerTransform)
        {
            if (_target == null || triggerTransform == null ||
                !TryGetMapPosition(
                _self,
                out Vector3 selfPosition) ||
                !TryGetMapPosition(
                _target,
                out Vector3 targetPosition))
            {
                return 0.0f;
            }

            Vector3 direction = targetPosition - selfPosition;

            direction.y = 0.0f;
            Vector3 forward = triggerTransform.forward;

            forward.y = 0.0f;

            if (direction.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f)
            {
                return 0.0f;
            }

            return Vector3.SignedAngle(forward.normalized, direction.normalized, Vector3.up);
        }

        private static bool TryGetMapPosition(UnitBehavior unit, out Vector3 position)
        {
            position = Vector3.zero;

            if (unit == null || unit.GetTacticalMapUnitBehavior() == null)
            {
                return false;
            }

            position = unit.GetTacticalMapUnitBehavior().transform.position;

            return true;
        }

        private void RefreshAimError()
        {
            _mainAimError = SampleSigned(
                _self != null ? _self.PlayerId : 0,
                _microSequence,
                _decisionSequence,
                1) * _difficulty.AimErrorDegrees;
            _subAimError = SampleSigned(
                _self != null ? _self.PlayerId : 0,
                _microSequence,
                _decisionSequence,
                2) * _difficulty.AimErrorDegrees;
            _decisionSequence++;
        }

        /// <summary>
        /// 狭い射界の兵装でも敵を射界内へ捉えられるよう、照準誤差を制限します。
        /// </summary>
        private static float ClampWeaponAimError(AiWeaponProfile weapon, float aimError)
        {
            float limit = AiCombatDecisionPolicy.ResolveAimLimit(
                Mathf.Abs(aimError),
                weapon != null ? weapon.AttackArcDegrees * 0.5f : 360.0f);

            return Mathf.Sign(aimError) * limit;
        }

        /// <summary>
        /// 誤差を加える前の実際の武器方向から、射界内で発射できるか判定します。
        /// </summary>
        private bool IsWeaponAimAligned(AiWeaponProfile weapon, float targetAngle)
        {
            return weapon != null && Mathf.Abs(targetAngle) <=
                AiCombatDecisionPolicy.ResolveAimLimit(_difficulty.AimToleranceDegrees, weapon.AttackArcDegrees);
        }

        private static float SampleSigned(int playerId, int microSequence, int decisionSequence, int channel)
        {
            unchecked
            {
                uint value = (uint)(playerId + 1) * 747796405u;

                value ^= (uint)(microSequence + 1) * 2891336453u;
                value ^= (uint)(decisionSequence + 1) * 277803737u;
                value ^= (uint)channel * 1402946737u;
                value ^= value >> 16;
                value *= 2246822519u;
                value ^= value >> 13;
                float normalized = (value & 0x00FFFFFFu) / 16777215.0f;

                return normalized * 2.0f - 1.0f;
            }
        }
    }
}
