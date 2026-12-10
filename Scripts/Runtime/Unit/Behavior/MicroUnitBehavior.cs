using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.Serialization;

using PranaTactics.Board;
using PranaTactics.Controls;
using PranaTactics.Controls.AI;
using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.Networking;
using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Settings;
using PranaTactics.UI.Gameplay;
using PranaTactics.UI.Screens;
#if !EOS_DISABLE
using PranaTactics.Unit.Networking.EOS;
#endif
using PranaTactics.Unit.Movement;
using PranaTactics.Unit.Presentation;

namespace PranaTactics.Unit
{
    /// <summary>
    /// Micro Phaseにおけるユニットの移動、照準、Pranam操作、
    /// 視認状態および撃破時の表示を管理します。
    /// </summary>
    /// <remarks>
    /// 操作権限を持つクライアントでは、プレイヤーまたはAIから
    /// <see cref="UnitInputState"/>を取得してユニットを操作します。
    ///
    /// 操作権限を持たないクライアントでは、ネットワークから受信した
    /// 照準情報を補間して表示へ反映します。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class MicroUnitBehavior :
        UnitBehaviorBase,
        IPunObservable,
        IMicroMovementParticipant
    {
        /// <summary>
        /// 水平移動または落下移動の到着判定距離です。
        /// </summary>
        private const float k_ArrivalThreshold = 0.05f;

        /// <summary>
        /// 地形に阻まれた移動要求を再試行する間隔です。
        /// </summary>
        private const double k_TerrainMoveRetrySeconds = 0.25;

        /// <summary>
        /// 弾道を外れるのに必要な移動距離へ、余裕があれば加えるマス数です。
        /// </summary>
        private const float k_AutoEvasionExtraCells = 0.3f;

        private Camera _attackCaptureCamera;
        private bool _isAttackCaptureViewActive;

        internal bool HasAttackCaptureCamera => _attackCaptureCamera != null;
        internal Camera ActiveAttackCaptureCamera => _isAttackCaptureViewActive ? _attackCaptureCamera : null;

        /// <summary>
        /// 撮影カメラを関連付け、撮影対象の間だけ一人称の攻撃表示を有効にします。
        /// </summary>
        internal void SetAttackCaptureCamera(Camera camera, bool isViewed)
        {
            _attackCaptureCamera = camera;
            _isAttackCaptureViewActive = isViewed;
        }

        /// <summary>
        /// 発射準備中のShooter弾を保持します。
        /// </summary>
        private readonly HashSet<UnityEngine.Object> _preparingShooterProjectiles = new();

        /// <summary>
        /// 一斉射ごとに射線予測を共有する発射待ち状態です。
        /// </summary>
        private readonly Dictionary<(string Volley, bool IsMain), AiDelayedLaunchGuard> _aiDelayedLaunches = new();

        /// <summary>
        /// 発射位置を維持するために現在停止を要求している一斉射です。
        /// </summary>
        private readonly HashSet<AiDelayedLaunchGuard> _aiDelayedLaunchHolds = new();

        internal bool CanAiFireWhileMoving => _unitStatus?.HasMigrationPath == true &&
            UnitManager.Instance?.IsAIMoveEnabled(_unitStatus.PlayerId) == true;

        /// <summary>
        /// シールドの配置と大きさの基準になる、ダメージ判定用カプセルのワールド形状を取得します。
        /// </summary>
        /// <param name="center">
        /// カプセルの中心位置です。
        /// </param>
        /// <param name="radius">
        /// カプセルの半径です。
        /// </param>
        /// <param name="halfAxis">
        /// カプセルの中心から端の半球の中心へ向かうベクトルです。
        /// </param>
        internal bool TryGetShieldBody(out Vector3 center, out float radius, out Vector3 halfAxis)
        {
            center = transform.position;
            radius = 0.0f;
            halfAxis = Vector3.zero;
            if (Model == null || !Model.TryGetComponent(out CapsuleCollider capsule))
            {
                return false;
            }

            Transform body = capsule.transform;
            Vector3 right = body.TransformVector(Vector3.right);
            Vector3 up = body.TransformVector(Vector3.up);
            Vector3 forward = body.TransformVector(Vector3.forward);
            Vector3 axis;
            float radialScale;
            switch (capsule.direction)
            {
                case 0:
                    axis = right;
                    radialScale = Mathf.Max(up.magnitude, forward.magnitude);
                    break;
                case 2:
                    axis = forward;
                    radialScale = Mathf.Max(right.magnitude, up.magnitude);
                    break;
                default:
                    axis = up;
                    radialScale = Mathf.Max(right.magnitude, forward.magnitude);
                    break;
            }

            center = body.TransformPoint(capsule.center);
            radius = capsule.radius * radialScale;
            float halfLength = Mathf.Max(0.0f, capsule.height * axis.magnitude * 0.5f - radius);
            halfAxis = axis.normalized * halfLength;
            return radius > 0.0f;
        }

        public override bool IsMovementLocked
        {
            get
            {
                _preparingShooterProjectiles.RemoveWhere(projectile => projectile == null);
                return base.IsMovementLocked || IsSniperAimLocked || _preparingShooterProjectiles.Count > 0;
            }
        }

        /// <summary>
        /// 弾の発射準備が終了するまで移動をロックします。
        /// </summary>
        public void RegisterShooterPreparation(UnityEngine.Object projectile)
        {
            if (projectile != null)
            {
                _preparingShooterProjectiles.Add(projectile);
            }
        }

        /// <summary>
        /// 発射または破棄された弾の移動ロックを解除します。
        /// </summary>
        public void ReleaseShooterPreparation(UnityEngine.Object projectile)
        {
            _preparingShooterProjectiles.Remove(projectile);
        }

        /// <summary>
        /// 同じ一斉射に属する弾へ一つの射線予測を割り当てます。
        /// </summary>
        internal AiDelayedLaunchGuard RegisterAiDelayedLaunch(string volley, bool isMain)
        {
            if (UnitManager.Instance?.HasMicroMovementAuthority != true || !CanAiFireWhileMoving)
            {
                return null;
            }

            var key = (volley, isMain);
            if (!_aiDelayedLaunches.TryGetValue(key, out AiDelayedLaunchGuard guard))
            {
                guard = new AiDelayedLaunchGuard(this, key);
                _aiDelayedLaunches.Add(key, guard);
            }

            guard.AddProjectile();
            return guard;
        }

        /// <summary>
        /// 発射までの接地移動を見積もります。落下や跳躍中の軌道は変更しません。
        /// </summary>
        internal bool TryPredictAiLaunchDisplacement(float seconds, out Vector3 displacement,
            bool requireCompletePrediction = false)
        {
            displacement = Vector3.zero;
            return IsAdvancing && !IsMovementLocked && !IsHoldingAiLaunch && _traversalMotor != null &&
                _traversalMotor.TryPredictWalk(seconds, ResolveTraversalSpeed(out _), out displacement,
                    requireCompletePrediction);
        }

        /// <summary>
        /// 行動力と経路を保持したまま接地移動を一時停止します。
        /// </summary>
        internal void HoldAiDelayedLaunch(AiDelayedLaunchGuard guard)
        {
            _aiDelayedLaunchHolds.Add(guard);
            _traversalMotor?.PauseWalk();
            _velocity = Vector3.zero;
        }

        /// <summary>
        /// 発射または破棄が完了した一斉射の停止を解除します。
        /// </summary>
        internal void ReleaseAiDelayedLaunch(AiDelayedLaunchGuard guard)
        {
            _aiDelayedLaunchHolds.Remove(guard);
            if (_aiDelayedLaunches.TryGetValue(guard.Key, out AiDelayedLaunchGuard current) && current == guard)
            {
                _aiDelayedLaunches.Remove(guard.Key);
            }
        }

        private bool IsHoldingAiLaunch => _aiDelayedLaunchHolds.Count > 0 && !IsAirborne;

        /// <summary>
        /// 通常走行速度で横へ回避するときの一時的な目標です。
        /// </summary>
        private Vector3? _autoEvasionTarget;

        internal bool IsAutoEvading => _autoEvasionTarget.HasValue;

        /// <summary>
        /// 元の弾道へ戻る前に待つ、予測着弾時刻です。
        /// </summary>
        private float _autoEvasionResumeAt;

        /// <summary>
        /// 被弾予測と回避先の再評価時刻です。
        /// </summary>
        private float _nextAutoEvasionAt;

        /// <summary>
        /// 身体寸法・接地・段差・ジャンプを共有する移動設定です。
        /// </summary>
        [Header("Terrain Movement")]
        [SerializeField]
        private MicroTraversalSettings _traversalSettings = new();

        /// <summary>
        /// 地形移動の実行状態とホスト交代時の復元情報です。
        /// </summary>
        private MicroTraversalMotor _traversalMotor;

        /// <summary>
        /// 目的地が空いているのに身体位置が進まない状態を監視します。
        /// </summary>
        private readonly MicroMovementRecovery _movementRecovery = new();

        /// <summary>
        /// 前回の裁定更新で観測した身体位置です。
        /// </summary>
        private Vector3 _lastRecoveryPosition;

        /// <summary>
        /// 地形で拒否された同じ移動先を毎フレーム再探索しないための期限です。
        /// </summary>
        private (Vector2Int Destination, double RetryAt)? _terrainMoveRetry;

        /// <summary>
        /// 占有を避け、元の経路へ合流するまでに実行するマスです。
        /// </summary>
        private readonly List<Vector2Int> _detourPath = new();

        /// <summary>
        /// 合流時に消化する元の経路のマス数です。
        /// </summary>
        private int _detourMergeSteps;

        /// <summary>
        /// 通行可能な迂回が見つからなかった場合の次の探索時刻です。
        /// </summary>
        private double _nextDetourSearchAt;

        private Vector3 _restoredTraversalVelocity;
        private bool _restoredTraversalAirborne;
        private Vector3 _restoredLandingPosition;
        private float _restoredTraversalGravity;

        /// <summary>
        /// 1マス移動の現在進捗です。
        /// </summary>
        private float _movementProgress;

        /// <summary>
        /// 待機再開時の行動力二重消費を防ぐ目標です。
        /// </summary>
        private Vector2Int? _paidMovementDestination;

        /// <summary>
        /// 移動による累積行動力消費です。
        /// </summary>
        private int _movementCost;

        /// <summary>
        /// ホッパーで消費した累積プラーナと、受理前の移動に必要なコストです。
        /// </summary>
        private int _hopperPranaCost;
        private int _pendingHopperCost;

        /// <summary>
        /// 元の計画経路で消化が確定した累積マス数です。
        /// </summary>
        private int _completedMovementSteps;

        /// <summary>
        /// 移動状態の同期連番です。
        /// </summary>
        private int _movementSequence;

        /// <summary>
        /// 移動を開始したミクロフェイズのターンです。
        /// </summary>
        private int _movementTurn;

        /// <summary>
        /// フェイズ終了状態を同期済みかどうかです。
        /// </summary>
        private bool _hasFinalMovementPublished;

        /// <summary>
        /// 最後に受信した移動連番です。
        /// </summary>
        private int _receivedMovementSequence;

        /// <summary>
        /// 移動同期の次回送信時刻です。
        /// </summary>
        private float _nextMovementPublishTime;

        /// <summary>
        /// 遠隔Unitの補間先です。
        /// </summary>
        private Vector3 _remoteMovementPosition;

        /// <summary>
        /// 遠隔Unitの位置を受信済みかどうかです。
        /// </summary>
        private bool _hasRemoteMovementPosition;

        public int MovementPlayerId => _unitStatus != null ? _unitStatus.PlayerId : -1;
        public long OccupiedCell => EncodeCell(_currentCoordinate);
        public long DestinationCell => EncodeCell(_nextCoordinate);
        public bool IsMovementAlive => _unitStatus != null && !_isDead;
        public bool IsAirborne => _traversalMotor != null ? _traversalMotor.IsAirborne : _restoredTraversalAirborne;
        public bool IsAdvancing => IsMovementAlive &&
            _movementType != MovementType.None && !_isDirectMove;
        public float SecondsToArrival
        {
            get
            {
                if (_traversalMotor == null || _autoEvasionTarget.HasValue ||
                    (_pranamManager != null && _pranamManager.HasActiveMeleeAttack))
                {
                    return float.PositiveInfinity;
                }

                if (_traversalMotor.IsComplete)
                {
                    return 0.0f;
                }

                if ((IsMovementLocked || IsHoldingAiLaunch) &&
                    (!_traversalMotor.IsFollowingJump || _unitBehavior.IsGravityRestrained))
                {
                    return float.PositiveInfinity;
                }

                float speed = ResolveTraversalSpeed(out float jumpSpeedMultiplier);
                return _traversalMotor.GetSecondsToArrival(speed, jumpSpeedMultiplier);
            }
        }

#if !EOS_DISABLE
        /// <summary>
        /// EOS照準情報を送信できる最短間隔です。
        /// </summary>
        private const float k_AimSendInterval = 0.05f;

        /// <summary>
        /// 照準が変化していない場合にも送信する間隔です。
        /// </summary>
        private const float k_AimHeartbeatInterval = 0.25f;

        /// <summary>
        /// 照準状態の変更として扱う最小角度です。
        /// </summary>
        private const float k_AimAngleThreshold = 0.5f;
#endif

        /// <summary>
        /// ネットワーク照準状態の補間速度です。
        /// </summary>
        private const float k_AimInterpolationSpeed = 18.0f;

        /// <summary>
        /// MainとSubの視点切り替え時の既定回転速度です。
        /// </summary>
        private const float k_DefaultPerspectiveTurnSpeed = 720.0f;

        /// <summary>
        /// プレイヤーの感度設定に依存しないAIの最大照準速度です。
        /// </summary>
        private const float k_AiAimDegreesPerSecond = 180.0f;

        /// <summary>
        /// 上下視点回転の既定最小角度です。
        /// </summary>
        private const float k_DefaultMinimumPitch = -89.0f;

        /// <summary>
        /// 上下視点回転の既定最大角度です。
        /// </summary>
        private const float k_DefaultMaximumPitch = 89.0f;

        /// <summary>
        /// ジャンプ軌道の既定追加高度です。
        /// </summary>
        private const float k_DefaultJumpHeight = 2.0f;

        /// <summary>
        /// 速度計算時の0除算を防ぐ最小経過時間です。
        /// </summary>
        private const float k_MinimumDeltaTime = 0.000001f;

        /// <summary>
        /// スナイパーの自動照準回転速度です。
        /// </summary>
        private const float k_SniperAutoAimTurnSpeed =
            180.0f;

        /// <summary>
        /// スナイパー自動照準を完了したと判定する角度差です。
        /// </summary>
        private const float k_SniperAutoAimTolerance =
            0.5f;

        /// <summary>
        /// 自動照準方向を有効と判断する
        /// 最小二乗距離です。
        /// </summary>
        private const float k_MinimumSniperAimSqrMagnitude =
            0.0001f;

        private enum MovementType
        {
            None,

            Horizontal,

            Jump
        }

        /// <summary>
        /// 戦術マップ上のユニット動作です。
        /// </summary>
        [Header("References")]
        [SerializeField]
        private TacticalMapUnitBehavior _mapUnitBehavior;

        /// <summary>
        /// MainおよびSubのPranam使用を管理します。
        /// </summary>
        [SerializeField]
        private PranamManager _pranamManager;

        /// <summary>
        /// Main Pranamの向きを参照するオブジェクトです。
        /// </summary>
        [FormerlySerializedAs("_mainTriggers")]
        [SerializeField]
        private GameObject _mainPranamRoot;

        /// <summary>
        /// Sub Pranamの向きを参照するオブジェクトです。
        /// </summary>
        [FormerlySerializedAs("_subTriggers")]
        [SerializeField]
        private GameObject _subPranamRoot;

        /// <summary>
        /// このユニットに対する攻撃予測を管理します。
        /// </summary>
        [SerializeField]
        private AttackPrediction _attackPrediction;

        /// <summary>
        /// 上下視点回転の最小角度です。
        /// </summary>
        [Header("Aim")]
        [FormerlySerializedAs("_MinimumPitch")]
        [Range(-89.0f, 0.0f)]
        [SerializeField]
        private float _minimumPitch =
            k_DefaultMinimumPitch;

        /// <summary>
        /// 上下視点回転の最大角度です。
        /// </summary>
        [FormerlySerializedAs("_MaximumPitch")]
        [Range(0.0f, 89.0f)]
        [SerializeField]
        private float _maximumPitch =
            k_DefaultMaximumPitch;

        /// <summary>
        /// MainとSubの視点切り替え時の回転速度です。
        /// </summary>
        [Min(1.0f)]
        [SerializeField]
        private float _perspectiveTurnSpeed =
            k_DefaultPerspectiveTurnSpeed;

        /// <summary>
        /// 自動ジャンプで足場の上へ確保する余裕の高さです。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _jumpHeight =
            k_DefaultJumpHeight;

        /// <summary>
        /// 照準および視認の詳細をログへ出力するかどうかです。
        /// </summary>
        [Header("Debug")]
        [SerializeField]
        private bool _enableDebugLogging;

        /// <summary>
        /// AIなどから設定されるユニット入力です。
        /// </summary>
        private IUnitInput _unitInput;

        /// <summary>
        /// 現在の移動状態です。
        /// </summary>
        private MovementType _movementType;

        /// <summary>
        /// ジャンプ移動開始時の位置です。
        /// </summary>
        private Vector3 _moveStartPosition;

        /// <summary>
        /// Main Pranam側の視点を使用しているかどうかです。
        /// </summary>
        private bool _isMainPranamPerspective =
            true;

        /// <summary>
        /// MainとSubの視点切り替え回転中かどうかです。
        /// </summary>
        private bool _isTurningPerspective;

        /// <summary>
        /// ユニット本体の水平回転角度です。
        /// </summary>
        private float _yaw;

        /// <summary>
        /// カメラの垂直回転角度です。
        /// </summary>
        private float _pitch;

        /// <summary>
        /// ネットワークから受信したユニット本体の水平回転角度です。
        /// </summary>
        private float _networkYaw;

        /// <summary>
        /// ネットワークから受信したカメラの垂直回転角度です。
        /// </summary>
        private float _networkPitch;

        /// <summary>
        /// ネットワークから受信したMain Pranamの水平回転角度です。
        /// </summary>
        private float _networkMainYaw;

        /// <summary>
        /// ネットワークから受信したSub Pranamの水平回転角度です。
        /// </summary>
        private float _networkSubYaw;

        /// <summary>
        /// ネットワークから受信した使用中の視点です。
        /// </summary>
        private bool _networkIsMainPranamPerspective =
            true;

        /// <summary>
        /// 視点切り替え後の目標水平角度です。
        /// </summary>
        private float _targetYaw;

#if !EOS_DISABLE
        /// <summary>
        /// EOSで照準状態を同期するコンポーネントです。
        /// </summary>
        private EosUnitNetwork _eosUnitNetwork;

        /// <summary>
        /// EOSで一度以上照準状態を送信したかどうかです。
        /// </summary>
        private bool _hasSentAimState;

        /// <summary>
        /// EOSで最後に照準状態を送信した時刻です。
        /// </summary>
        private float _lastAimSendTime =
            float.NegativeInfinity;

        /// <summary>
        /// EOSで最後に送信したユニット水平角度です。
        /// </summary>
        private float _lastSentUnitYaw;

        /// <summary>
        /// EOSで最後に送信した垂直角度です。
        /// </summary>
        private float _lastSentPitch;

        /// <summary>
        /// EOSで最後に送信したMain Pranamの水平角度です。
        /// </summary>
        private float _lastSentMainYaw;

        /// <summary>
        /// EOSで最後に送信したSub Pranamの水平角度です。
        /// </summary>
        private float _lastSentSubYaw;

        /// <summary>
        /// EOSで最後に送信した使用中の視点です。
        /// </summary>
        private bool _lastSentIsMainPranamPerspective;
#endif

        /// <summary>
        /// 現在スナイパー照準操作を
        /// ロックしているプラーナムです。
        /// </summary>
        private SniperBase _activeSniper;

        /// <summary>
        /// 現在スナイパーによって
        /// 視点操作がロックされているかどうかを示します。
        /// </summary>
        /// <remarks>
        /// スナイパー処理全体のロックである
        /// <see cref="_activeSniper"/>とは独立して管理します。
        ///
        /// 発射後のスコープ表示が終了した時点で<c>false</c>となり、
        /// Pranamの硬直中であっても視点操作のみ再開できます。
        /// </remarks>
        private bool _isSniperViewLocked;

        /// <summary>
        /// 現在スナイパー照準中の武器が
        /// Main側かどうかを示します。
        /// </summary>
        private bool _sniperAimIsMain;

        /// <summary>
        /// Micro Phase開始時の初期化が完了しているかどうかです。
        /// </summary>
        private bool _isMicroPhaseInitialized;

        /// <summary>
        /// 移動要求をネットワークへ送信済みかどうかです。
        /// </summary>
        private bool _isMoveRequestPending;

        /// <summary>
        /// ユニットが撃破状態かどうかです。
        /// </summary>
        private bool _isDead;

        /// <summary>
        /// UIによる操作ブロックが前フレームから継続しているかどうかです。
        /// </summary>
        private bool _wasBlockedByUi;

        /// <summary>
        /// 最後にネットワークへ要求した移動速度です。
        /// </summary>
        private float _lastRequestedMoveSpeed =
            float.NaN;

        public bool IsMainPranamPerspective
        {
            get
            {
                return _isMainPranamPerspective;
            }
        }

        public bool IsSniperAimLocked
        {
            get
            {
                CleanupInvalidSniperAimLock();

                return _activeSniper != null;
            }
        }

        public bool IsSniperViewLocked
        {
            get
            {
                CleanupInvalidSniperAimLock();

                return _activeSniper != null &&
                    _isSniperViewLocked;
            }
        }

        public bool IsSniperAimMain
        {
            get
            {
                return IsSniperAimLocked &&
                    _sniperAimIsMain;
            }
        }

        public bool IsDead
        {
            get
            {
                return _isDead;
            }
        }

        /// <summary>
        /// 初期カメラ状態とネットワーク照準状態を設定します。
        /// </summary>
        private void Awake()
        {
            if (!TryGetComponent<MicroUnitFacingView>(out _))
            {
                gameObject.AddComponent<MicroUnitFacingView>();
            }
            InitializeNetworkAimState();
#if !EOS_DISABLE
            ResolveEosUnitNetwork();
#endif

            MatchPhaseManager phaseManager =
                MatchPhaseManager.Instance;

            SwitchCamera(
                phaseManager != null &&
                phaseManager.CurrentPhase ==
                MatchPhase.Micro);

            GameFlowManager gameFlowManager =
                GameFlowManager.Instance;

            if (gameFlowManager != null &&
                gameFlowManager.IsWeaponDebugEnabled &&
                UnitCamera != null)
            {
                UnitCamera.transform.position =
                    new Vector3(
                        0.0f,
                        20.0f,
                        -10.0f);
            }
        }

        /// <summary>
        /// 子オブジェクトの初期化後に照準状態を再取得します。
        /// </summary>
        private void Start()
        {
            InitializeNetworkAimState();
        }

        /// <summary>
        /// 移動ロック、フェイズ、入力、照準同期および移動を更新します。
        /// </summary>
        protected override void Update()
        {
            base.Update();

            if (_unitStatus == null)
            {
                return;
            }

            if (_isDead)
            {
                return;
            }

            MatchPhaseManager phaseManager =
                MatchPhaseManager.Instance;

            if (phaseManager == null)
            {
                return;
            }

            if (phaseManager.CurrentPhase !=
                MatchPhase.Micro)
            {
                EndMicroPhase();

                return;
            }

            UnitManager unitManager =
                UnitManager.Instance;

            if (unitManager == null)
            {
                return;
            }

            bool isLocalPlayerUnit =
                _unitStatus.PlayerId ==
                unitManager.ControlledUnitId;

            bool canExecuteUnitLogic =
                unitManager.CanExecuteUnitLogic(
                    _unitStatus.PlayerId);

            if (canExecuteUnitLogic)
            {
                UpdateAuthoritativeUnit(
                    isLocalPlayerUnit);
            }
            else
            {
                ApplyRemoteAimInterpolation();
                if (unitManager.HasMicroMovementAuthority && _isMicroPhaseInitialized)
                {
                    RequestNextMigrationMove();
                }
            }

            if (unitManager.HasMicroMovementAuthority)
            {
                if (_isDirectMove)
                {
                    DirectMove();
                }
            }
            else if (_hasRemoteMovementPosition)
            {
                transform.position = Vector3.Lerp(
                    transform.position, _remoteMovementPosition,
                    1.0f - Mathf.Exp(-25.0f * Time.deltaTime));
            }
        }

        /// <summary>
        /// Photon経由で照準状態を送受信します。
        /// </summary>
        /// <param name="stream">
        /// Photonの送受信ストリームです。
        /// </param>
        /// <param name="info">
        /// Photonメッセージ情報です。
        /// </param>
        public void OnPhotonSerializeView(
            PhotonStream stream,
            PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                stream.SendNext(
                    _yaw);

                stream.SendNext(
                    _pitch);

                stream.SendNext(
                    GetTransformWorldYaw(
                        GetMainPranamTransform(),
                        _yaw));

                stream.SendNext(
                    GetTransformWorldYaw(
                        GetSubPranamTransform(),
                        _yaw));

                stream.SendNext(
                    _isMainPranamPerspective);

                return;
            }

            _networkYaw =
                Convert.ToSingle(
                    stream.ReceiveNext());

            _networkPitch =
                Mathf.Clamp(
                    Convert.ToSingle(
                        stream.ReceiveNext()),
                    _minimumPitch,
                    _maximumPitch);

            _networkMainYaw =
                Convert.ToSingle(
                    stream.ReceiveNext());

            _networkSubYaw =
                Convert.ToSingle(
                    stream.ReceiveNext());

            _networkIsMainPranamPerspective =
                Convert.ToBoolean(
                    stream.ReceiveNext());
        }

        /// <summary>
        /// 現在のボード座標を取得します。
        /// </summary>
        public override Vector2Int GetCurrentCoordinate()
        {
            return _currentCoordinate;
        }

        /// <summary>
        /// このユニットを所有するプレイヤーIDを取得します。
        /// </summary>
        /// <returns>
        /// 所有プレイヤーIDです。
        /// </returns>
        public int PlayerId()
        {
            return _unitStatus != null
                ? _unitStatus.PlayerId
                : -1;
        }

        /// <summary>
        /// Main Pranamの向きを管理するTransformを取得します。
        /// </summary>
        public Transform GetMainPranamTransform()
        {
            return _mapUnitBehavior != null
                ? _mapUnitBehavior.GetMainTriggerTransform()
                : null;
        }

        /// <summary>
        /// Sub Pranamの向きを管理するTransformを取得します。
        /// </summary>
        public Transform GetSubPranamTransform()
        {
            return _mapUnitBehavior != null
                ? _mapUnitBehavior.GetSubTriggerTransform()
                : null;
        }

        /// <summary>
        /// Main Pranamの向きを管理するTransformを取得します。
        /// </summary>
        /// <remarks>
        /// 既存コードとの互換性維持用です。
        /// 新しいコードでは<see cref="GetMainPranamTransform"/>を使用してください。
        /// </remarks>
        [Obsolete(
            "Use GetMainPranamTransform instead.")]
        public Transform GetMainTriggerTransform()
        {
            return GetMainPranamTransform();
        }

        /// <summary>
        /// Sub Pranamの向きを管理するTransformを取得します。
        /// </summary>
        /// <remarks>
        /// 既存コードとの互換性維持用です。
        /// 新しいコードでは<see cref="GetSubPranamTransform"/>を使用してください。
        /// </remarks>
        [Obsolete(
            "Use GetSubPranamTransform instead.")]
        public Transform GetSubTriggerTransform()
        {
            return GetSubPranamTransform();
        }

        /// <summary>
        /// PranamManagerを初期化します。
        /// </summary>
        public void InitializePranam()
        {
            _pranamManager?.Initialize();
        }

        /// <summary>
        /// 指定されたMainまたはSubのPranamを切り替えます。
        /// </summary>
        /// <param name="isMain">
        /// Main側を切り替える場合は<c>true</c>、
        /// Sub側を切り替える場合は<c>false</c>です。
        /// </param>
        /// <param name="slotNumber">
        /// 切り替えるPranamのスロット番号です。
        /// </param>
        /// <returns>
        /// 切り替えに成功した場合は<c>true</c>です。
        /// </returns>
        /// <remarks>
        /// スナイパー照準中、または対象側のPranamが
        /// 硬直中の場合は切り替えません。
        /// </remarks>
        public bool TrySelectPranam(
            bool isMain,
            int slotNumber)
        {
            if (_pranamManager == null)
            {
                return false;
            }

            return _pranamManager.TrySelectPranam(
                isMain,
                slotNumber);
        }

        /// <summary>
        /// PranamManagerを初期化します。
        /// </summary>
        /// <remarks>
        /// 既存コードとの互換性維持用です。
        /// 新しいコードでは<see cref="InitializePranam"/>を使用してください。
        /// </remarks>
        [Obsolete(
            "Use InitializePranam instead.")]
        public void AddTrigger()
        {
            InitializePranam();
        }

        /// <summary>
        /// このユニットを撃破状態へ変更します。
        /// </summary>
        public void SetDead()
        {
            if (_isDead)
            {
                return;
            }

            _isDead =
                true;

            ReleaseAllPranam();
            ResetSniperControlState();
            if (Model != null)
            {
                Model.SetActive(false);
            }
            ShowEliminationEffect();
        }

        /// <summary>
        /// ユニット本体の水平角度を設定します。
        /// </summary>
        public void SetYaw(
            float yaw)
        {
            _yaw =
                yaw;

            _networkYaw =
                yaw;

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);
        }

        /// <summary>
        /// 視点と主・副兵装の水平角度を揃え、視点切り替え中の回転を停止します。
        /// </summary>
        public void AlignPerspectiveAndPranamYaw(float yaw)
        {
            _isTurningPerspective = false;
            _targetYaw = yaw;
            SetYaw(yaw);
            SetWorldYaw(GetMainPranamTransform(), yaw);
            SetWorldYaw(GetSubPranamTransform(), yaw);
            _networkMainYaw = yaw;
            _networkSubYaw = yaw;
        }

        /// <summary>
        /// 主兵装の向きへ視点を戻し、切り替え途中の回転を終了します。
        /// </summary>
        public void ResetToMainPerspective()
        {
            _isMainPranamPerspective = true;
            _networkIsMainPranamPerspective = true;
            _isTurningPerspective = false;
            Transform mainPranam = GetMainPranamTransform();

            _targetYaw = mainPranam != null ? mainPranam.eulerAngles.y : transform.eulerAngles.y;
            SetYaw(_targetYaw);
        }

        /// <summary>
        /// Unitの初期化時に割り当てられた兵装管理コンポーネントを取得します。
        /// </summary>
        internal PranamBehavior GetPranamBehavior(bool isMain)
        {
            return isMain ? _pranamManager?.MainPranamBehavior : _pranamManager?.SubPranamBehavior;
        }

        public int MainPranamSlotIndex => _pranamManager?.MainPranamBehavior?.SelectedSlotIndex ?? -1;

        public int SubPranamSlotIndex => _pranamManager?.SubPranamBehavior?.SelectedSlotIndex ?? -1;

        public bool IsPerspectiveTransitioning => _isTurningPerspective;

        /// <summary>
        /// カメラの垂直角度を設定します。
        /// </summary>
        public void SetPitch(
            float pitch)
        {
            _pitch =
                Mathf.Clamp(
                    pitch,
                    _minimumPitch,
                    _maximumPitch);

            _networkPitch =
                _pitch;

            ApplyCameraPitch();
        }

        /// <summary>
        /// 指定されたスナイパーが
        /// 現在照準を開始可能か判定します。
        /// </summary>
        public bool CanBeginSniperAim(
            SniperBase sniper,
            bool isMain)
        {
            CleanupInvalidSniperAimLock();

            if (sniper == null)
            {
                return false;
            }

            if (_isTurningPerspective)
            {
                return false;
            }

            if (_isMainPranamPerspective !=
                isMain)
            {
                return false;
            }

            if (_activeSniper != null &&
                !ReferenceEquals(
                    _activeSniper,
                    sniper))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// スナイパー照準用の操作ロックを開始します。
        /// </summary>
        /// <param name="sniper">
        /// 照準を開始するスナイパーです。
        /// </param>
        /// <param name="isMain">
        /// Main側のスナイパーの場合は<c>true</c>です。
        /// </param>
        /// <returns>
        /// ロックを開始できた場合は<c>true</c>です。
        /// </returns>
        public bool TryBeginSniperAimLock(
            SniperBase sniper,
            bool isMain)
        {
            if (!CanBeginSniperAim(
                    sniper,
                    isMain))
            {
                return false;
            }

            _activeSniper =
                sniper;

            _sniperAimIsMain =
                isMain;

            _isSniperViewLocked =
                true;

            _isTurningPerspective =
                false;

            return true;
        }

        /// <summary>
        /// 無効化された旧スナイパーが照準ロックとして
        /// 残っている場合にロック状態を解除します。
        /// </summary>
        private void CleanupInvalidSniperAimLock()
        {
            if (_activeSniper == null)
            {
                _sniperAimIsMain =
                    false;

                _isSniperViewLocked =
                    false;

                return;
            }

            if (_activeSniper.isActiveAndEnabled &&
                _activeSniper.gameObject.activeInHierarchy)
            {
                return;
            }

            _activeSniper =
                null;

            _sniperAimIsMain =
                false;

            _isSniperViewLocked =
                false;
        }

        /// <summary>
        /// 指定されたスナイパーによる
        /// 視点操作ロックだけを解除します。
        /// </summary>
        /// <param name="sniper">
        /// 視点ロックを解除するスナイパーです。
        /// </param>
        /// <remarks>
        /// スナイパー処理全体のロックは解除しません。
        ///
        /// そのため、呼び出し後も
        /// <see cref="IsSniperAimLocked"/>は<c>true</c>のままとなり、
        /// 武器使用や武器切替などの制限は維持されます。
        /// </remarks>
        public void ReleaseSniperViewLock(
            SniperBase sniper)
        {
            if (_activeSniper == null ||
                !ReferenceEquals(
                    _activeSniper,
                    sniper))
            {
                return;
            }

            _isSniperViewLocked =
                false;
        }

        /// <summary>
        /// 指定されたスナイパーの
        /// 照準操作ロックを完全に解除します。
        /// </summary>
        public void ReleaseSniperAimLock(
            SniperBase sniper)
        {
            if (_activeSniper == null ||
                !ReferenceEquals(
                    _activeSniper,
                    sniper))
            {
                return;
            }

            _activeSniper =
                null;

            _sniperAimIsMain =
                false;

            _isSniperViewLocked =
                false;
        }

        /// <summary>
        /// スナイパー照準中にカメラとPranamを
        /// 指定されたワールド座標へ向けます。
        /// </summary>
        /// <returns>
        /// 対象中央への照準が完了している場合は<c>true</c>です。
        /// </returns>
        public bool UpdateSniperAutoAim(
            SniperBase sniper,
            Vector3 targetPosition)
        {
            if (_activeSniper == null ||
                !ReferenceEquals(
                    _activeSniper,
                    sniper))
            {
                return false;
            }

            Transform cameraTransform =
                UnitCamera != null
                    ? UnitCamera.transform
                    : transform;

            Vector3 direction =
                targetPosition -
                cameraTransform.position;

            if (direction.sqrMagnitude <
                k_MinimumSniperAimSqrMagnitude)
            {
                return false;
            }

            Quaternion targetRotation =
                Quaternion.LookRotation(
                    direction.normalized,
                    Vector3.up);

            float targetYaw =
                targetRotation.eulerAngles.y;

            float targetPitch =
                NormalizeSignedAngle(
                    targetRotation.eulerAngles.x);

            targetPitch =
                Mathf.Clamp(
                    targetPitch,
                    _minimumPitch,
                    _maximumPitch);

            float maximumDelta =
                k_SniperAutoAimTurnSpeed *
                Time.deltaTime;

            _yaw =
                Mathf.MoveTowardsAngle(
                    _yaw,
                    targetYaw,
                    maximumDelta);

            _pitch =
                Mathf.MoveTowardsAngle(
                    _pitch,
                    targetPitch,
                    maximumDelta);

            _pitch =
                Mathf.Clamp(
                    _pitch,
                    _minimumPitch,
                    _maximumPitch);

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);

            ApplyCameraPitch();

            Transform pranamTransform =
                _sniperAimIsMain
                    ? GetMainPranamTransform()
                    : GetSubPranamTransform();

            if (pranamTransform != null)
            {
                SetWorldYaw(
                    pranamTransform,
                    _yaw);
            }

            float yawDifference =
                Mathf.Abs(
                    Mathf.DeltaAngle(
                        _yaw,
                        targetYaw));

            float pitchDifference =
                Mathf.Abs(
                    Mathf.DeltaAngle(
                        _pitch,
                        targetPitch));

            return yawDifference <=
                    k_SniperAutoAimTolerance &&
                pitchDifference <=
                    k_SniperAutoAimTolerance;
        }

        /// <summary>
        /// 0～360度表現の角度を
        /// -180～180度へ変換します。
        /// </summary>
        private static float NormalizeSignedAngle(
            float angle)
        {
            if (angle > 180.0f)
            {
                angle -=
                    360.0f;
            }

            return angle;
        }

        /// <summary>
        /// EOS P2Pで受信した照準状態を
        /// 補間用の目標値へ反映します。
        /// </summary>
        public void ApplyNetworkAimState(
            float unitYaw,
            float pitch,
            float mainYaw,
            float subYaw,
            bool isMainPranamPerspective)
        {
            _networkYaw =
                unitYaw;

            _networkPitch =
                Mathf.Clamp(
                    pitch,
                    _minimumPitch,
                    _maximumPitch);

            _networkMainYaw =
                mainYaw;

            _networkSubYaw =
                subYaw;

            _networkIsMainPranamPerspective =
                isMainPranamPerspective;
        }

        /// <summary>
        /// Micro Phase盤面上の指定座標の位置を取得します。
        /// </summary>
        protected override Vector3 GetMoveCoordinatePosition(
            int x,
            int y)
        {
            BoardManager boardManager =
                BoardManager.Instance;

            return boardManager != null
                ? boardManager.GetMicroPhaseHexCellPosition(
                    x,
                    y)
                : transform.position;
        }

        /// <summary>
        /// Micro Phase盤面上の指定座標のスケールを取得します。
        /// </summary>
        protected override Vector3 GetMoveCoordinateScale(
            int x,
            int y)
        {
            BoardManager boardManager =
                BoardManager.Instance;

            return boardManager != null
                ? boardManager.GetMicroPhaseHexCellScale(
                    x,
                    y)
                : Vector3.zero;
        }

        /// <summary>
        /// 攻撃予測コンポーネントを取得します。
        /// </summary>
        public AttackPrediction GetAttackPrediction()
        {
            return _attackPrediction;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 検証シーンで指定した位置に立っているときのワールド座標を取得します。
        /// </summary>
        internal bool TryProjectValidationPosition(Vector3 position, out Vector3 groundedPosition)
        {
            groundedPosition = position;
            return EnsureTraversalMotor() && _traversalMotor.TryProject(position, out groundedPosition);
        }
#endif

        /// <summary>
        /// テレポート移動完了後の状態を更新します。
        /// </summary>
        protected override void TeleportMoveEnd(
            Vector2Int coordinate)
        {
            FinishAutoEvasion();
            _traversalMotor?.Reset();
            if (EnsureTraversalMotor() && _traversalMotor.TryProject(transform.position, out Vector3 surface))
            {
                transform.position = surface;
            }

            _currentCoordinate =
                coordinate;

            _nextCoordinate =
                default;

            _towardPosition =
                default;

            _isMoveRequestPending =
                false;

            _movementType =
                MovementType.None;
            _movementProgress = 0.0f;
            _paidMovementDestination = null;
            ClearMigrationDetour();

            _unitStatus?.SetMovable(
                false);
            BoardManager.Instance?.Traps?.NotifyUnitEnteredCell(_unitBehavior, _currentCoordinate);
        }

        /// <summary>
        /// 指定されたMicro Phase座標への移動を開始します。
        /// </summary>
        public override void LerpMoveToCoordinate(
            int x,
            int y)
        {
            TryLerpMoveToCoordinate(x, y);
        }

        /// <summary>
        /// 実行中の移動と兵装で共有する行動力から、次の1マスを移動できるか判定します。
        /// </summary>
        public bool CanAffordMovement()
        {
            if (_unitStatus == null)
            {
                return false;
            }

            var rule = GameRuleManager.Instance?.CurrentRule;

            return rule != null && (_paidMovementDestination.HasValue || !rule.UseActionPoint ||
                _unitStatus.CanAffordProactiveness(_unitStatus.MoveProactivenessCost));
        }

        /// <summary>
        /// 移動を受理した場合だけtrueを返し、戦術マップとの同期に使用します。
        /// </summary>
        public bool TryLerpMoveToCoordinate(int x, int y)
        {
            UnitManager manager = UnitManager.Instance;
            if (_unitStatus == null || _isDead || manager == null || !manager.HasMicroMovementAuthority)
            {
                return false;
            }

            BeginMicroPhaseIfNeeded(MovementPlayerId == manager.ControlledUnitId);
            _nextMovementPublishTime = 0.0f;
            _isMoveRequestPending = false;
            if (_isDead || _hasFinalMovementPublished || _isDirectMove || _autoEvasionTarget.HasValue ||
                IsAirborne || IsMovementLocked || IsHoldingAiLaunch ||
                (_pranamManager != null && _pranamManager.HasActiveMeleeAttack) ||
                !CanAffordMovement() || _unitStatus.IsMovable)
            {
                return false;
            }

            Vector2Int destination = new Vector2Int(x, y);
            bool followsMigration = _unitStatus.TryGetNextMigrationCoordinate(out Vector2Int planned) &&
                destination == planned;
            if (!followsMigration && _detourPath.Count > 0)
            {
                return false;
            }

            if (followsMigration && _detourPath.Count > 0)
            {
                destination = _detourPath[0];
            }

            if (manager.IsMicroCellUnavailable(destination, MovementPlayerId))
            {
                if (!followsMigration || !TryBuildMigrationDetour(manager))
                {
                    return false;
                }

                destination = _detourPath[0];
            }

            if (destination == _currentCoordinate || !CanAffordMovementStep(destination))
            {
                return false;
            }

            if ((_terrainMoveRetry.HasValue && _terrainMoveRetry.Value.Destination == destination &&
                Time.timeAsDouble < _terrainMoveRetry.Value.RetryAt) || !TryPrepareHopperClimb(destination))
            {
                return false;
            }

            if (!TryPrepareTerrainMove(destination))
            {
                _terrainMoveRetry = (destination, Time.timeAsDouble + k_TerrainMoveRetrySeconds);
                return false;
            }

            _terrainMoveRetry = null;
            _nextCoordinate = destination;
            transform.position = _traversalMotor.Position;
            _towardPosition = _traversalMotor.Target;
            LerpMoveStart();
            return _unitStatus.IsMovable;
        }

        /// <summary>
        /// 競合で中断した一歩の支払いを、迂回の最初の一歩へ繰り越します。
        /// </summary>
        private bool IsMovementStepPaid(Vector2Int destination)
        {
            return _paidMovementDestination.HasValue &&
                (_paidMovementDestination.Value == destination || _detourPath.Count > 0);
        }

        /// <summary>
        /// 支払い済みの一歩を含め、選択した移動を開始できるか確認します。
        /// </summary>
        private bool CanAffordMovementStep(Vector2Int destination)
        {
            return IsMovementStepPaid(destination) || GameRuleManager.Instance?.CurrentRule?.UseActionPoint != true ||
                _unitStatus.CanAffordProactiveness(_unitStatus.MoveProactivenessCost);
        }

        /// <summary>
        /// 占有と段差を避け、実際に通れる最短の合流経路を選びます。
        /// </summary>
        private bool TryBuildMigrationDetour(UnitManager manager)
        {
            BoardManager board = BoardManager.Instance;
            if (board == null || board.GetMicroPhaseHexCell(_currentCoordinate.x, _currentCoordinate.y) == null ||
                _unitStatus.CurrentMoveSpeed <= 0.0f ||
                Time.timeAsDouble < _nextDetourSearchAt || !EnsureTraversalMotor())
            {
                return false;
            }

            _nextDetourSearchAt = Time.timeAsDouble + k_TerrainMoveRetrySeconds;
            int moveCost = _unitStatus.MoveProactivenessCost;
            int maximumSteps = int.MaxValue;
            if (GameRuleManager.Instance?.CurrentRule?.UseActionPoint == true && moveCost > 0)
            {
                maximumSteps = _unitStatus.Proactiveness / moveCost;
                if (_paidMovementDestination.HasValue && maximumSteps < int.MaxValue)
                {
                    maximumSteps++;
                }
            }

            HashSet<long> unavailable = manager.CaptureUnavailableMicroCells(MovementPlayerId);
            var route = new List<Vector2Int>();
            var positions = new Dictionary<Vector2Int, Vector3?> { { _currentCoordinate, transform.position } };
            var traversable = new Dictionary<(Vector2Int From, Vector2Int To), bool>();
            if (!TryFindRoute(checkTerrain: false, out int mergeSteps))
            {
                return false;
            }

            Vector2Int previous = _currentCoordinate;
            for (int index = 0; index < route.Count; index++)
            {
                Vector2Int next = route[index];
                if (!CanTraverseDetourStep(board, previous, next, positions, traversable))
                {
                    if (!TryFindRoute(checkTerrain: true, out mergeSteps))
                    {
                        return false;
                    }

                    break;
                }

                previous = next;
            }

            _detourPath.Clear();
            _detourPath.AddRange(route);
            _detourMergeSteps = mergeSteps;
            _nextDetourSearchAt = 0.0;
            return true;

            bool TryFindRoute(bool checkTerrain, out int originalSteps)
            {
                return MicroMigrationDetour.TryFind(_currentCoordinate, _unitStatus.MigrationPath, maximumSteps,
                    _unitStatus.CurrentHealth, cell => board.GetAdjacentHexCellCoordinates(cell.x, cell.y),
                    cell => !unavailable.Contains(EncodeCell(cell)) && board.GetMicroPhaseHexCell(cell.x, cell.y) != null,
                    (from, to) => GetDetourStepCost(board, from, to) is int cost &&
                        (!checkTerrain || CanTraverseDetourStep(board, from, to, positions, traversable)) ? cost : null,
                    route, out originalSteps);
            }
        }

        /// <summary>
        /// マス間の段数と装備を確認し、通行可能な場合の登坂費用を返します。
        /// </summary>
        private int? GetDetourStepCost(BoardManager board, Vector2Int from, Vector2Int to)
        {
            int fromFloor = board.GetMicroPhaseHexCell(from.x, from.y).GetFloor();
            int toFloor = board.GetMicroPhaseHexCell(to.x, to.y).GetFloor();
            bool climbPaid = from == _currentCoordinate && _paidMovementDestination == to;
            return _unitBehavior.TryGetHopperClimbCost(fromFloor, toFloor, climbPaid, out int climbCost)
                ? climbCost : null;
        }

        /// <summary>
        /// 通常の地形計画でマス間を通れるか調べ、探索中はその結果を再利用します。
        /// </summary>
        private bool CanTraverseDetourStep(BoardManager board, Vector2Int from, Vector2Int to,
            Dictionary<Vector2Int, Vector3?> positions, Dictionary<(Vector2Int From, Vector2Int To), bool> traversable)
        {
            if (traversable.TryGetValue((from, to), out bool canTraverse))
            {
                return canTraverse;
            }

            if (GetDetourPosition(from, positions) is Vector3 start && GetDetourPosition(to, positions) is Vector3 end)
            {
                SetTraversalClimbMultiplier(board.GetMicroPhaseHexCell(from.x, from.y).GetFloor(),
                    board.GetMicroPhaseHexCell(to.x, to.y).GetFloor());
                canTraverse = _traversalMotor.CanTraverse(start, end, Mathf.Max(0.1f, _unitStatus.MoveSpeed), _jumpHeight);
            }

            traversable.Add((from, to), canTraverse);
            return canTraverse;
        }

        /// <summary>
        /// 探索中に参照したマスの立ち位置を再利用します。
        /// </summary>
        private Vector3? GetDetourPosition(Vector2Int cell, Dictionary<Vector2Int, Vector3?> positions)
        {
            if (!positions.TryGetValue(cell, out Vector3? position))
            {
                position = TryCalculateMoveTargetPosition(cell.x, cell.y, out Vector3 target) ? target : null;
                positions.Add(cell, position);
            }

            return position;
        }

        /// <summary>
        /// 共通モーターを初回だけ生成します。
        /// </summary>
        private bool EnsureTraversalMotor()
        {
            if (_traversalMotor != null)
            {
                return true;
            }

            if (Model == null)
            {
                return false;
            }

            _traversalSettings ??= new MicroTraversalSettings();
            float maximumOffset = BoardManager.Instance != null ? BoardManager.Instance.CellsToDistance(0.1f) : 0.0f;
            _traversalMotor = new MicroTraversalMotor(_traversalSettings, transform, Model.transform.lossyScale.y, maximumOffset);
            return true;
        }

        /// <summary>
        /// 攻撃用の直接移動が屋根の縁や壁を越えないようにします。
        /// </summary>
        internal Vector3 LimitGroundedLunge(Vector3 target)
        {
            return EnsureTraversalMotor()
                ? _traversalMotor.LimitGroundedLunge(transform.position, target)
                : transform.position;
        }

        /// <summary>
        /// 段数による能力制限を確認し、実地形の検証前にホッパーの必要量を計算します。
        /// </summary>
        private bool TryPrepareHopperClimb(Vector2Int destination)
        {
            BoardManager board = BoardManager.Instance;
            HexCell from = board != null ? board.GetMicroPhaseHexCell(_currentCoordinate.x, _currentCoordinate.y) : null;
            HexCell to = board != null ? board.GetMicroPhaseHexCell(destination.x, destination.y) : null;
            bool alreadyPaid = _paidMovementDestination.HasValue && _paidMovementDestination.Value == destination;
            if (from == null || to == null || _unitBehavior == null ||
                !_unitBehavior.TryGetHopperClimbCost(from.GetFloor(), to.GetFloor(), alreadyPaid, out _pendingHopperCost))
            {
                return false;
            }
            SetTraversalClimbMultiplier(from.GetFloor(), to.GetFloor());
            return true;
        }

        /// <summary>
        /// マスの段差に合わせて、通常移動と迂回探索で使う跳躍高度を設定します。
        /// </summary>
        private void SetTraversalClimbMultiplier(int fromFloor, int toFloor)
        {
            int normal = Mathf.Max(1, _unitBehavior.NormalMaximumClimbStep);
            int rise = Mathf.Max(0, toFloor - fromFloor);
            _traversalSettings ??= new MicroTraversalSettings();
            _traversalSettings.SetClimbMultiplier(Mathf.Max(1.0f, (float)rise / normal));
        }

        /// <summary>
        /// マスは水平座標だけを参照し、高さはWallの実地形から取得します。
        /// </summary>
        protected override bool TryCalculateMoveTargetPosition(int x, int y, out Vector3 targetPosition)
        {
            targetPosition = transform.position;
            BoardManager board = BoardManager.Instance;
            return board != null && board.ContainsHexCell(x, y) && EnsureTraversalMotor() &&
                _traversalMotor.TryProject(board.GetMicroPhaseHexCellPosition(x, y), out targetPosition);
        }

        /// <summary>
        /// 行動力消費前に足場・身体の空間と指定経路近傍の曲がり角を検証します。
        /// </summary>
        /// <remarks>
        /// 曲がり角を通れない場合はマス中央を目指し、必要に応じて踏み切りのための後退も試します。
        /// </remarks>
        private bool TryPrepareTerrainMove(Vector2Int destination)
        {
            BoardManager board = BoardManager.Instance;
            if (board == null || !board.ContainsHexCell(destination.x, destination.y) || !EnsureTraversalMotor() ||
                !TryCalculateMoveTargetPosition(destination.x, destination.y, out Vector3 center))
            {
                return false;
            }

            Vector3 target = center;
            if (_detourPath.Count == 0 && _unitStatus.MigrationPath != null && _unitStatus.MigrationPath.Count > 1 &&
                _unitStatus.MigrationPath[0] == destination)
            {
                Vector2Int following = _unitStatus.MigrationPath[1];
                bool canContinue = !_hasFinalMovementPublished &&
                    (GameRuleManager.Instance?.CurrentRule?.UseActionPoint != true ||
                        _unitStatus.CanAffordProactiveness(_unitStatus.MoveProactivenessCost * 2));
                if (canContinue && !UnitManager.Instance.IsMicroCellUnavailable(following, MovementPlayerId) &&
                    TryCalculateMoveTargetPosition(following.x, following.y, out Vector3 next))
                {
                    Vector3 incoming = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
                    Vector3 outgoing = Vector3.ProjectOnPlane(next - center, Vector3.up);
                    float turn = Vector3.Dot(incoming.normalized, outgoing.normalized);
                    if (turn > -0.5f && turn < 0.98f)
                    {
                        float cut = Mathf.Min(_traversalSettings.CornerRadius, incoming.magnitude * 0.15f, outgoing.magnitude * 0.15f);
                        target -= incoming.normalized * cut;
                    }
                }
            }

            float speed = Mathf.Max(0.1f, _unitStatus.MoveSpeed);
            Vector3 entryVelocity = _detourPath.Count > 0 ? Vector3.zero : _velocity;
            return (target != center && _traversalMotor.TryPrepare(transform.position, target, entryVelocity, speed, _jumpHeight)) ||
                _traversalMotor.TryPrepareWithRecovery(transform.position, center, entryVelocity, speed, _jumpHeight);
        }

        /// <summary>
        /// 高さ差に応じて水平移動またはジャンプ移動を開始します。
        /// 1マスの移動開始時に、兵装と共有する行動力を消費します。
        /// </summary>
        protected override void LerpMoveStart()
        {
            _moveStartPosition = transform.position;
            _movementProgress = 0.0f;
            float heightDifference =
                Mathf.Abs(
                    transform.position.y -
                    _towardPosition.y);

            if (heightDifference <
                k_ArrivalThreshold)
            {
                _movementType =
                    MovementType.Horizontal;
            }
            else
            {
                _movementType =
                    MovementType.Jump;

                _moveStartPosition =
                    transform.position;

            }

            if (_unitStatus == null)
            {
                return;
            }

            if (!_paidMovementDestination.HasValue || _paidMovementDestination.Value != _nextCoordinate)
            {
                int cost = !IsMovementStepPaid(_nextCoordinate) && GameRuleManager.Instance?.CurrentRule?.UseActionPoint == true
                    ? _unitStatus.MoveProactivenessCost : 0;
                CalcProactiveness(cost);
                _movementCost += cost;
                _paidMovementDestination = _nextCoordinate;
                if (_pendingHopperCost > 0)
                {
                    _hopperPranaCost += _pendingHopperCost;
                    _unitBehavior.ApplyDamage(MovementPlayerId, _pendingHopperCost, false);
                }
            }

            if (!_unitStatus.IsAlive)
            {
                PublishMovementState();
                return;
            }
            _unitStatus.SetMovable(
                true);
        }

        /// <summary>
        /// 座標移動完了後に現在座標と移動経路を更新します。
        /// </summary>
        protected override void LerpMoveEnd()
        {
            _movementRecovery.Reset();
            _paidMovementDestination = null;
            _currentCoordinate =
                _nextCoordinate;

            int completedSteps = 1;
            if (_detourPath.Count > 0)
            {
                _detourPath.RemoveAt(0);
                completedSteps = _detourPath.Count == 0 ? _detourMergeSteps : 0;
                if (_detourPath.Count == 0)
                {
                    ClearMigrationDetour();
                }
            }

            _completedMovementSteps += completedSteps;
            ConsumeMigrationSteps(completedSteps);

            _nextCoordinate =
                default;

            _towardPosition =
                default;

            _movementType =
                MovementType.None;

            _isMoveRequestPending =
                false;

            _unitStatus?.SetMovable(false);

            _unitBehavior?
                .GetTacticalMapUnitBehavior()?
                .ForceCompleteLerpMove();
            BoardManager.Instance?.Traps?.NotifyUnitEnteredCell(_unitBehavior, _currentCoordinate);
        }

        /// <summary>
        /// 合流時に通過扱いとなる元の経路を消化します。
        /// </summary>
        private void ConsumeMigrationSteps(int count)
        {
            for (int index = 0; _unitStatus != null && index < count && _unitStatus.HasMigrationPath; index++)
            {
                _unitStatus.RemoveNextMigrationCoordinate();
            }
        }

        /// <summary>
        /// 経路への合流またはフェイズ終了時に迂回の状態を破棄します。
        /// </summary>
        private void ClearMigrationDetour()
        {
            _detourPath.Clear();
            _detourMergeSteps = 0;
            _nextDetourSearchAt = 0.0;
        }

        /// <summary>
        /// 移動同期の位置ベクトルを検証します。
        /// </summary>
        private static bool IsMovementVectorFinite(Vector3 value)
        {
            return IsMovementValueFinite(value.x) && IsMovementValueFinite(value.y) && IsMovementValueFinite(value.z);
        }

        /// <summary>
        /// 移動同期の浮動小数点値を検証します。
        /// </summary>
        private static bool IsMovementValueFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>
        /// 座標を衝突判定用のキーへ変換します。
        /// </summary>
        private static long EncodeCell(Vector2Int coordinate)
        {
            return ((long)coordinate.x << 32) | (uint)coordinate.y;
        }

        /// <summary>
        /// 共通時間軸上で現在の速度に応じて移動を進めます。
        /// </summary>
        public void AdvanceMovement(float seconds)
        {
            if (_isDirectMove || !IsMovementAlive ||
                (_pranamManager != null && _pranamManager.HasActiveMeleeAttack) || !EnsureTraversalMotor())
            {
                return;
            }

            if (AdvanceAutoEvasion(seconds))
            {
                return;
            }

            if (IsHoldingAiLaunch && !IsMovementLocked)
            {
                _movementRecovery.Reset();
                return;
            }

            RecoverStalledMovement(seconds);

            if (_movementType == MovementType.None)
            {
                if (IsMovementLocked || IsAirborne)
                {
                    _traversalMotor.AdvancePassiveFall(transform.position, seconds);
                    transform.position = _traversalMotor.Position;
                    _velocity = _traversalMotor.Velocity;
                    _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementWorldPosition(_currentCoordinate, transform.position);
                }

                return;
            }

            if (!_traversalMotor.IsPrepared && !_traversalMotor.Restore(transform.position, _towardPosition,
                _restoredTraversalVelocity, _restoredTraversalAirborne, Mathf.Max(0.1f, _unitStatus.MoveSpeed), _jumpHeight,
                _restoredLandingPosition, _restoredTraversalGravity))
            {
                RecoverStalledMovement(seconds, planRejected: true);
                if (!_traversalMotor.IsPrepared)
                {
                    return;
                }
            }

            float speed = ResolveTraversalSpeed(out float jumpSpeedMultiplier);
            _traversalMotor.Advance(seconds, speed, IsMovementLocked, jumpSpeedMultiplier,
                finishJumpWhileLocked: !_unitBehavior.IsGravityRestrained);
            transform.position = _traversalMotor.Position;
            _velocity = _traversalMotor.Velocity;
            _movementProgress = _traversalMotor.Progress;
            _movementType = _traversalMotor.IsAirborne ? MovementType.Jump : MovementType.Horizontal;
            if (_traversalMotor.WasReplanRejected && !_traversalMotor.IsComplete && !_traversalMotor.IsAirborne)
            {
                RecoverStalledMovement(seconds, planRejected: true);
            }
            _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementWorldPosition(_currentCoordinate, transform.position);
        }

        /// <summary>
        /// 接地したUnitを一時的に横へ動かし、終了後は元の移動先への地形計画を再開します。
        /// </summary>
        private bool AdvanceAutoEvasion(float seconds)
        {
            if (IsMovementLocked || IsAirborne || _hasFinalMovementPublished ||
                !PranaTactics.Tutorial.TutorialSession.AllowsMigration(this))
            {
                FinishAutoEvasion();
                return false;
            }

            if (!_autoEvasionTarget.HasValue && !TryStartAutoEvasion())
            {
                return false;
            }

            if (!IsMovementValueFinite(seconds) || seconds <= 0.0f)
            {
                return true;
            }

            Vector3 previous = transform.position;
            Vector3 target = _autoEvasionTarget.Value;
            if (previous.Equals(target))
            {
                _velocity = Vector3.zero;
                if (Time.time >= _autoEvasionResumeAt)
                {
                    FinishAutoEvasion();
                }

                return true;
            }

            Vector3 next = Vector3.MoveTowards(previous, target, _unitStatus.MoveSpeed * seconds);
            Vector3 supported = _traversalMotor.LimitGroundedLunge(previous, next);
            if ((supported - next).sqrMagnitude > 0.0001f || !IsAutoEvasionClearOfUnits(previous, next))
            {
                FinishAutoEvasion();
                return true;
            }

            transform.position = next;
            _velocity = (next - previous) / seconds;
            _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementWorldPosition(_currentCoordinate, next);
            return true;
        }

        /// <summary>
        /// 現在の攻撃視点で回避できる弾を予測し、同じマス内に安全な移動先を探します。
        /// </summary>
        private bool TryStartAutoEvasion()
        {
            if (Time.time < _nextAutoEvasionAt || _unitStatus.MoveSpeed <= 0.0f ||
                _attackPrediction?.HasTrackedThreats != true)
            {
                return false;
            }

            _nextAutoEvasionAt = Time.time + 0.05f;
            PranamBehavior viewpoint = GetPranamBehavior(_isMainPranamPerspective);
            float angle = viewpoint?.GetActiveRuntimePranam()?.AutoEvasionAttackAngle ?? 0.0f;
            if (!_attackPrediction.TryGetEvasionThreat(transform.forward, angle, 0.5f,
                out AttackPrediction.ImpactPrediction threat, out float hitRadius))
            {
                return false;
            }

            Vector3 origin = transform.position;
            TryGetShieldBody(out _, out float bodyRadius, out _);
            float clearance = Mathf.Max(bodyRadius, hitRadius) + 0.2f;
            float availableDistance = _unitStatus.MoveSpeed * Mathf.Max(0.0f, threat.TimeToImpact - Time.deltaTime);
            if (!TryFindAutoEvasionTarget(origin, threat, clearance, availableDistance))
            {
                return false;
            }

            _autoEvasionResumeAt = Time.time + threat.TimeToImpact + 0.05f;
            _nextAutoEvasionAt = _autoEvasionResumeAt + 0.15f;
            _nextMovementPublishTime = 0.0f;
            _movementRecovery.Reset();
            return true;
        }

        /// <summary>
        /// 直進弾の軌道または真上からの落下位置から離れられる方向を探します。
        /// </summary>
        private bool TryFindAutoEvasionTarget(
            Vector3 origin,
            AttackPrediction.ImpactPrediction threat,
            float clearance,
            float availableDistance)
        {
            Vector3 side = Vector3.Cross(Vector3.up, threat.TravelDirection).normalized;
            Vector3 fromImpact = origin - threat.PredictedImpactPosition;
            fromImpact.y = 0.0f;
            if (side.sqrMagnitude < 0.01f && threat.TravelDirection.y < 0.0f)
            {
                float distanceToImpact = fromImpact.magnitude;
                Vector3 outward = fromImpact.sqrMagnitude > 0.0001f
                    ? fromImpact.normalized
                    : Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
                Vector3 across = Vector3.Cross(Vector3.up, outward);
                float distanceAcross = Mathf.Max(0.2f,
                    Mathf.Sqrt(Mathf.Max(0.0f, clearance * clearance - fromImpact.sqrMagnitude)));
                return TrySetAutoEvasionTarget(origin, outward,
                           Mathf.Max(0.2f, clearance - distanceToImpact), availableDistance) ||
                       TrySetAutoEvasionTarget(origin, across, distanceAcross, availableDistance) ||
                       TrySetAutoEvasionTarget(origin, -across, distanceAcross, availableDistance) ||
                       TrySetAutoEvasionTarget(origin, -outward, clearance + distanceToImpact, availableDistance);
            }

            if (side.sqrMagnitude < 0.01f)
            {
                side = transform.right;
            }

            float offset = Vector3.Dot(fromImpact, side);
            if (offset < 0.0f)
            {
                side = -side;
                offset = -offset;
            }

            return TrySetAutoEvasionTarget(origin, side, Mathf.Max(0.2f, clearance - offset), availableDistance) ||
                   TrySetAutoEvasionTarget(origin, -side, clearance + offset, availableDistance);
        }

        /// <summary>
        /// 着弾までに移動できる範囲で長めの回避先を優先し、必要なら最短の回避先を使います。
        /// </summary>
        private bool TrySetAutoEvasionTarget(Vector3 origin, Vector3 direction, float minimumDistance, float availableDistance)
        {
            BoardManager board = BoardManager.Instance;
            if (board == null || minimumDistance > availableDistance)
            {
                return false;
            }

            HexCell cell = board.GetMicroPhaseHexCell(_currentCoordinate.x, _currentCoordinate.y);
            HexCell destination = IsAdvancing ? board.GetMicroPhaseHexCell(_nextCoordinate.x, _nextCoordinate.y) : null;
            float radius = board.CellsToDistance(0.48f);
            float preferredDistance = Mathf.Min(availableDistance,
                minimumDistance + board.CellsToDistance(k_AutoEvasionExtraCells));

            return TryCommitAutoEvasionTarget(origin, origin + direction * preferredDistance, cell, destination, radius) ||
                (preferredDistance > minimumDistance &&
                    TryCommitAutoEvasionTarget(origin, origin + direction * minimumDistance, cell, destination, radius));
        }

        /// <summary>
        /// 占有マスの範囲内で、足場・壁・他Unitを確認して回避先を確定します。
        /// </summary>
        private bool TryCommitAutoEvasionTarget(
            Vector3 origin,
            Vector3 target,
            HexCell cell,
            HexCell destination,
            float radius)
        {
            if (!IsInsideAutoEvasionCell(cell, origin, target, radius) &&
                !IsInsideAutoEvasionCell(destination, origin, target, radius))
            {
                return false;
            }

            Vector3 supported = _traversalMotor.LimitGroundedLunge(origin, target);
            if ((supported - target).sqrMagnitude > 0.0001f || !IsAutoEvasionClearOfUnits(origin, target))
            {
                return false;
            }

            _autoEvasionTarget = target;
            return true;
        }

        /// <summary>
        /// 回避中に占有していない隣接マスへ入らないようにします。
        /// </summary>
        private static bool IsInsideAutoEvasionCell(HexCell cell, Vector3 from, Vector3 to, float radius)
        {
            if (cell == null || radius <= 0.0f)
            {
                return false;
            }

            Vector3 center = cell.transform.position;
            center.y = from.y;
            return (center - from).sqrMagnitude <= radius * radius && (center - to).sqrMagnitude <= radius * radius;
        }

        /// <summary>
        /// 他Unitの身体と交差しない回避だけを許可します。
        /// </summary>
        private bool IsAutoEvasionClearOfUnits(Vector3 from, Vector3 to)
        {
            TryGetShieldBody(out _, out float ownRadius, out Vector3 ownAxis);
            Vector3 step = to - from;
            foreach (UnitBehavior unit in UnitManager.Instance.GetAllUnitBehaviors())
            {
                MicroUnitBehavior other = unit.GetMicroUnitBehavior();
                if (other == null || other == this || !other.IsMovementAlive ||
                    !other.TryGetShieldBody(out Vector3 center, out float otherRadius, out Vector3 otherAxis))
                {
                    continue;
                }

                float radius = ownRadius + otherRadius;
                float height = radius + Mathf.Abs(ownAxis.y) + Mathf.Abs(otherAxis.y);
                if (Mathf.Abs(center.y - from.y) > height)
                {
                    continue;
                }

                center.y = from.y;
                float along = Mathf.Clamp01(Vector3.Dot(center - from, step) / Mathf.Max(0.00001f, step.sqrMagnitude));
                if ((center - (from + step * along)).sqrMagnitude < radius * radius)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 一時移動を終了し、残りの予定経路を現在の位置から再計画させます。
        /// </summary>
        private void FinishAutoEvasion()
        {
            if (!_autoEvasionTarget.HasValue)
            {
                return;
            }

            _autoEvasionTarget = null;
            _velocity = Vector3.zero;
            _restoredTraversalVelocity = Vector3.zero;
            _restoredTraversalAirborne = false;
            _traversalMotor?.Reset();
            _nextMovementPublishTime = 0.0f;
        }

        /// <summary>
        /// 地形計画の拒否時や進捗のない状態が続いた場合に、ホスト側で移動状態を再構築します。
        /// </summary>
        /// <remarks>
        /// 速度ゼロ、硬直、占有待ち、行動力不足は停止異常として扱いません。
        /// 地形計画の拒否が明示された更新では停止時間を待たず、安全に通れる経路を再探索します。
        /// 到着と経路消費は通常裁定で行います。
        /// </remarks>
        private void RecoverStalledMovement(float seconds, bool planRejected = false)
        {
            bool madeProgress = !transform.position.Equals(_lastRecoveryPosition);
            _lastRecoveryPosition = transform.position;
            UnitManager manager = UnitManager.Instance;
            if (manager == null || !manager.HasMicroMovementAuthority ||
                !_isMicroPhaseInitialized || _hasFinalMovementPublished || _isDirectMove ||
                (_pranamManager != null && _pranamManager.HasActiveMeleeAttack) ||
                IsMovementLocked || _traversalMotor.IsAirborne || !IsMovementValueFinite(_unitStatus.CurrentMoveSpeed) ||
                _unitStatus.CurrentMoveSpeed <= 0.0f || !CanAffordMovement() ||
                _unitStatus.MigrationPath == null || _unitStatus.MigrationPath.Count == 0 ||
                !PranaTactics.Tutorial.TutorialSession.AllowsMigration(this))
            {
                _movementRecovery.Reset();
                return;
            }

            Vector2Int destination = _detourPath.Count > 0 ? _detourPath[0] : _unitStatus.MigrationPath[0];
            if (destination == _currentCoordinate ||
                (IsAdvancing && _nextCoordinate != destination) ||
                manager.IsMicroCellUnavailable(destination, MovementPlayerId))
            {
                _movementRecovery.Reset();
                return;
            }

            if ((!planRejected && !_movementRecovery.ShouldRecover(EncodeCell(destination), madeProgress, seconds)) ||
                !IsMovementVectorFinite(transform.position) ||
                !CanAffordMovementStep(destination) ||
                !TryPrepareHopperClimb(destination) ||
                !TryCalculateMoveTargetPosition(destination.x, destination.y, out Vector3 target) ||
                !_traversalMotor.TryPrepareWithRecovery(transform.position, target, Vector3.zero,
                    Mathf.Max(0.1f, _unitStatus.MoveSpeed), _jumpHeight))
            {
                return;
            }

            _nextCoordinate = destination;
            _towardPosition = _traversalMotor.Target;
            _terrainMoveRetry = null;
            _movementRecovery.Reset();
            _isMoveRequestPending = false;
            LerpMoveStart();
            _nextMovementPublishTime = 0.0f;
            Debug.LogWarning($"Micro movement recovered: PlayerId={MovementPlayerId}, Destination={destination}", this);
        }

        /// <summary>
        /// ヴェロスの効果を反映した移動速度とジャンプ倍率を取得します。
        /// </summary>
        private float ResolveTraversalSpeed(out float jumpSpeedMultiplier)
        {
            jumpSpeedMultiplier = 1.0f;
            BoardManager board = BoardManager.Instance;
            float normalSpeed = _unitStatus != null ? _unitStatus.CurrentMoveSpeed : 0.0f;
            return board != null && board.Acceleration != null && _unitBehavior != null && _unitStatus != null
                ? board.Acceleration.ResolveMovementSpeed(MovementPlayerId, normalSpeed, _unitStatus.MoveSpeed,
                    _unitBehavior.HitMovementMultiplier, out jumpSpeedMultiplier)
                : normalSpeed;
        }

        /// <summary>
        /// ホストの占有裁定で到着を確定します。
        /// </summary>
        public void CompleteMovement()
        {
            _nextMovementPublishTime = 0.0f;
            LerpMoveEnd();
            RequestNextMigrationMove();
            if (!_unitStatus.IsMovable)
            {
                _velocity = Vector3.zero;
                _traversalMotor?.Reset();
            }

            _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementWorldPosition(_currentCoordinate, transform.position);
        }

        /// <summary>
        /// 経路を消費せずに直前の確定マスで停止します。
        /// </summary>
        /// <remarks>
        /// 競合解決と同じ更新内で位置を戻し、到着したUnitとの重なりを防ぎます。
        /// 停止や移動ロック中でも確定マスで待機します。
        /// </remarks>
        public void BlockMovement()
        {
            FinishAutoEvasion();
            _movementRecovery.Reset();
            _traversalMotor?.Reset();
            _nextDetourSearchAt = 0.0;
            if (TryCalculateMoveTargetPosition(_currentCoordinate.x, _currentCoordinate.y, out Vector3 confirmedPosition))
            {
                transform.position = confirmedPosition;
            }
            _movementProgress = 0.0f;
            _movementType = MovementType.None;
            _isMoveRequestPending = false;
            _unitStatus.SetMovable(false);
            _velocity = Vector3.zero;
            _nextMovementPublishTime = 0.0f;
            _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementPosition(
                _currentCoordinate, _currentCoordinate, 0.0f);
        }

        /// <summary>
        /// ホストが確定した現在状態を定期同期します。
        /// </summary>
        public void PublishMovementState(bool isFinal = false)
        {
            if (!isFinal && Time.unscaledTime < _nextMovementPublishTime)
            {
                return;
            }

            _nextMovementPublishTime = Time.unscaledTime +
                (_unitStatus.IsMovable || _isDirectMove || _autoEvasionTarget.HasValue ? 0.1f : 0.5f);
            _unitBehavior.PublishMicroMovement(new MicroMovementSnapshot
            {
                Turn = _movementTurn,
                IsFinal = isFinal,
                Sequence = ++_movementSequence,
                Coordinate = _currentCoordinate,
                Destination = _nextCoordinate,
                Position = transform.position,
                IsMoving = _unitStatus.IsMovable || _autoEvasionTarget.HasValue,
                MovementCost = _movementCost,
                HopperPranaCost = _hopperPranaCost,
                CompletedSteps = _completedMovementSteps,
                DetourPath = _detourPath.Count > 0 ? _detourPath.ToArray() : null,
                DetourMergeSteps = _detourMergeSteps,
                StartPosition = _moveStartPosition,
                TargetPosition = _towardPosition,
                Progress = _movementProgress,
                MovementKind = (int)_movementType,
                HasPaidDestination = _paidMovementDestination.HasValue,
                PaidDestination = _paidMovementDestination.GetValueOrDefault(),
                IsDirectMoving = _isDirectMove,
                DirectTargetPosition = _directTargetPosition,
                LinearVelocity = _traversalMotor != null && _traversalMotor.IsAirborne
                    ? _traversalMotor.SnapshotVelocity : _velocity,
                IsAirborne = _traversalMotor != null && _traversalMotor.IsAirborne,
                LandingPosition = _traversalMotor != null ? _traversalMotor.LandingPosition : transform.position,
                TraversalGravity = _traversalMotor != null ? _traversalMotor.CurrentGravity : _traversalSettings.Gravity
            });
        }

        /// <summary>
        /// 未到着の移動を直前の確定マスで終了して最終状態を同期します。
        /// </summary>
        public void FinalizeMicroMovement()
        {
            if (_hasFinalMovementPublished || _unitStatus == null || _isDead)
            {
                return;
            }

            _hasFinalMovementPublished = true;
            FinishAutoEvasion();
            _traversalMotor?.Reset();
            if (TryCalculateMoveTargetPosition(_currentCoordinate.x, _currentCoordinate.y, out Vector3 position))
            {
                transform.position = position;
            }

            _movementType = MovementType.None;
            _movementProgress = 0.0f;
            _isDirectMove = false;
            _isMoveRequestPending = false;
            _paidMovementDestination = null;
            ClearMigrationDetour();
            _velocity = Vector3.zero;
            _unitStatus.SetMovable(false);
            if (UnitManager.Instance != null && UnitManager.Instance.HasMicroMovementAuthority)
            {
                PublishMovementState(true);
                _unitBehavior.ApplyTeleportMoveToCoordinate(_currentCoordinate.x, _currentCoordinate.y);
            }
        }

        /// <summary>
        /// 同じターンの移動状態または直前ターンの終了状態だけを受理します。
        /// </summary>
        private static bool CanApplyMovementTurn(MicroMovementSnapshot snapshot)
        {
            MatchPhaseManager phaseManager = MatchPhaseManager.Instance;
            int turn = MatchManager.Instance != null ? MatchManager.Instance.CurrentTurn : 0;
            if (phaseManager == null)
            {
                return false;
            }

            if (phaseManager.CurrentPhase == MatchPhase.Micro)
            {
                return snapshot.Turn == turn;
            }

            return snapshot.IsFinal &&
                (phaseManager.CurrentPhase == MatchPhase.Macro || phaseManager.CurrentPhase == MatchPhase.MacroTransition) &&
                (snapshot.Turn == turn || snapshot.Turn == turn - 1);
        }

        /// <summary>
        /// ホストの確定状態だけを受信側へ反映します。
        /// </summary>
        public void ApplyMovementState(MicroMovementSnapshot snapshot)
        {
            if (snapshot == null || _unitStatus == null || _isDead ||
                !CanApplyMovementTurn(snapshot) ||
                UnitManager.Instance == null || UnitManager.Instance.HasMicroMovementAuthority ||
                snapshot.Sequence <= _receivedMovementSequence ||
                !IsMovementValueFinite(snapshot.Position.x) || !IsMovementValueFinite(snapshot.Position.y) || !IsMovementValueFinite(snapshot.Position.z) ||
                !IsMovementValueFinite(snapshot.Progress) || snapshot.Progress < 0.0f || snapshot.Progress > 1.0f ||
                !IsMovementVectorFinite(snapshot.StartPosition) || !IsMovementVectorFinite(snapshot.TargetPosition) ||
                !IsMovementVectorFinite(snapshot.DirectTargetPosition) ||
                snapshot.MovementKind < (int)MovementType.None || snapshot.MovementKind > (int)MovementType.Jump ||
                snapshot.MovementCost < _movementCost || snapshot.CompletedSteps < _completedMovementSteps ||
                snapshot.HopperPranaCost < _hopperPranaCost)
            {
                return;
            }

            bool isMicro = MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
            if (isMicro)
            {
                BeginMicroPhaseIfNeeded(MovementPlayerId == UnitManager.Instance.ControlledUnitId);
            }

            Vector2Int previousCoordinate = _currentCoordinate;
            _traversalMotor?.Reset();
            _restoredTraversalVelocity = IsMovementVectorFinite(snapshot.LinearVelocity) ? snapshot.LinearVelocity : Vector3.zero;
            _restoredTraversalAirborne = snapshot.IsAirborne;
            _restoredTraversalGravity = snapshot.TraversalGravity;
            _restoredLandingPosition = IsMovementVectorFinite(snapshot.LandingPosition) ? snapshot.LandingPosition : snapshot.Position;
            _receivedMovementSequence = snapshot.Sequence;
            _movementSequence = Mathf.Max(_movementSequence, snapshot.Sequence);
            _moveStartPosition = snapshot.StartPosition;
            _towardPosition = snapshot.TargetPosition;
            _movementProgress = snapshot.Progress;
            _movementType = (MovementType)snapshot.MovementKind;
            _paidMovementDestination = snapshot.HasPaidDestination ? snapshot.PaidDestination : (Vector2Int?)null;
            _isDirectMove = snapshot.IsDirectMoving;
            _directTargetPosition = snapshot.DirectTargetPosition;
            if (isMicro)
            {
                CalcProactiveness(snapshot.MovementCost - _movementCost);
            }

            _movementCost = snapshot.MovementCost;
            int hopperCost = snapshot.HopperPranaCost - _hopperPranaCost;
            _hopperPranaCost = snapshot.HopperPranaCost;
            if (hopperCost > 0)
            {
                _unitBehavior.ApplyDamage(MovementPlayerId, hopperCost, false);
            }
            ClearMigrationDetour();
            if (isMicro)
            {
                ConsumeMigrationSteps(snapshot.CompletedSteps - _completedMovementSteps);
                if (snapshot.DetourPath is { Length: > 0 } && snapshot.DetourMergeSteps > 0 &&
                    snapshot.DetourMergeSteps <= _unitStatus.MigrationPath.Count &&
                    snapshot.DetourPath[snapshot.DetourPath.Length - 1] ==
                    _unitStatus.MigrationPath[snapshot.DetourMergeSteps - 1])
                {
                    _detourPath.AddRange(snapshot.DetourPath);
                    _detourMergeSteps = snapshot.DetourMergeSteps;
                }
            }

            _completedMovementSteps = snapshot.CompletedSteps;
            _currentCoordinate = snapshot.Coordinate;
            _nextCoordinate = snapshot.Destination;
            if (isMicro)
            {
                _unitStatus.SetMovable(snapshot.IsMoving && _movementType != MovementType.None);
            }

            _isMoveRequestPending = false;
            _remoteMovementPosition = snapshot.Position;
            _velocity = _hasRemoteMovementPosition ? (snapshot.Position - transform.position) / 0.1f : Vector3.zero;
            _hasRemoteMovementPosition = true;
            if (!snapshot.IsMoving && !snapshot.IsDirectMoving)
            {
                transform.position = snapshot.Position;
                _velocity = Vector3.zero;
            }

            bool shouldUpdateMap = isMicro || previousCoordinate != _currentCoordinate ||
                _unitStatus.MigrationPath.Count == 0;
            if (shouldUpdateMap)
            {
                _unitBehavior.GetTacticalMapUnitBehavior()?.ApplyMicroMovementWorldPosition(_currentCoordinate, snapshot.Position);
            }

            _hasFinalMovementPublished = snapshot.IsFinal;
            if (snapshot.IsFinal && shouldUpdateMap)
            {
                _unitBehavior.ApplyTeleportMoveToCoordinate(_currentCoordinate.x, _currentCoordinate.y);
            }
        }

        /// <summary>
        /// AIなどが使用するユニット入力を設定します。
        /// </summary>
        public void SetUnitInput(
            IUnitInput unitInput)
        {
            _unitInput =
                unitInput;
        }

        /// <summary>
        /// 外部から設定されたユニット入力を解除します。
        /// </summary>
        public void ClearUnitInput()
        {
            _unitInput =
                null;
        }

        /// <summary>
        /// 操作引き継ぎ時にAIの押しっぱなし状態を解除します。移動経路と消費済み行動力は保持します。
        /// </summary>
        public void ReleaseControlInput()
        {
            ReleaseAllPranam();
            ResetSniperControlState();
            ClearUnitInput();
            ResetToMainPerspective();
        }

        /// <summary>
        /// AIの照準を維持しながら、観戦中のUnitだけスコープを表示します。
        /// </summary>
        internal void RefreshObservedSniperScope()
        {
            if (_activeSniper != null)
            {
                _activeSniper.RefreshObservedScope();
            }
        }

        /// <summary>
        /// 撃破と操作引き継ぎの際、照準の自動追従とズーム・補助カメラを解除します。
        /// </summary>
        /// <remarks>
        /// 兵装はMapUnit側にも存在するため、所有Unit全体から狙撃兵装を取得します。
        /// 移動経路、行動力と兵装の硬直時間は保持します。
        /// </remarks>
        private void ResetSniperControlState()
        {
            if (_unitBehavior != null)
            {
                foreach (SniperBase sniper in _unitBehavior.GetComponentsInChildren<SniperBase>(true))
                {
                    sniper.CancelAiming();
                }
            }

            foreach (SniperScopeController scope in GetComponentsInChildren<SniperScopeController>(true))
            {
                scope.EndAim();
            }

            _activeSniper = null;
            _sniperAimIsMain = false;
            _isSniperViewLocked = false;
        }

        /// <summary>
        /// 現在のユニットに対応する入力状態を取得します。
        /// </summary>
        private UnitInputState GetCurrentInputState()
        {
            if (_unitInput != null)
            {
                return _unitInput.CurrentState;
            }

            UnitManager unitManager =
                UnitManager.Instance;

            InputManager inputManager =
                InputManager.Instance;

            if (unitManager != null &&
                inputManager != null &&
                _unitStatus != null &&
                _unitStatus.PlayerId ==
                unitManager.ControlledUnitId)
            {
                return inputManager.CurrentState;
            }

            return new UnitInputState
            {
                SelectedSlotNumber = -1
            };
        }

        /// <summary>
        /// 入力状態に応じて移動速度を変更します。
        /// </summary>
        private void UpdateMoveSpeed(
            UnitInputState state)
        {
            if (_unitStatus == null ||
                _unitBehavior == null)
            {
                return;
            }

            float targetSpeed;

            if (state.IsStopping)
            {
                targetSpeed =
                    0.0f;
            }
            else if (state.IsWalking)
            {
                targetSpeed =
                    _unitStatus.WalkMoveSpeed;
            }
            else
            {
                targetSpeed =
                    _unitStatus.MoveSpeed;
            }

            targetSpeed *= _unitBehavior.HitMovementMultiplier;

            if (!float.IsNaN(
                    _lastRequestedMoveSpeed) &&
                Mathf.Approximately(
                    _lastRequestedMoveSpeed,
                    targetSpeed))
            {
                return;
            }

            _lastRequestedMoveSpeed =
                targetSpeed;

            _unitBehavior.SetMoveSpeed(
                targetSpeed);
        }

        /// <summary>
        /// MainおよびSub Pranamの照準方向を入力に応じて回転します。
        /// </summary>
        private void RotatePranamPerspective(
            UnitInputState state)
        {
            GameRuleManager gameRuleManager =
                GameRuleManager.Instance;

            if (gameRuleManager == null ||
                !gameRuleManager
                    .CurrentRule
                    .AllowPranamRotate)
            {
                return;
            }

            Vector2 primaryAxis =
                state.PrimaryAxis;

            bool isAiInput = _unitInput is AIUnitInput;
            float aiRotationScale = k_AiAimDegreesPerSecond * Time.deltaTime;

            float primaryPitch =
                primaryAxis.y *
                (isAiInput ? aiRotationScale : SettingsManager.Current.MouseSensitivity);

            float primaryYaw =
                primaryAxis.x *
                (isAiInput ? aiRotationScale : SettingsManager.Current.MouseSensitivity);

            if (_isMainPranamPerspective)
            {
                RotateCamera(
                    primaryPitch,
                    primaryYaw);
            }

            if (!Mathf.Approximately(
                    primaryYaw,
                    0.0f))
            {
                _mapUnitBehavior?.RotateMainTrigger(
                    primaryYaw);
            }

            Vector2 secondaryAxis =
                state.SecondaryAxis;

            float secondaryPitch =
                secondaryAxis.y *
                (isAiInput ? aiRotationScale : SettingsManager.Current.KeyboardSensitivity * Time.deltaTime);

            float secondaryYaw =
                secondaryAxis.x *
                (isAiInput ? aiRotationScale : SettingsManager.Current.KeyboardSensitivity * Time.deltaTime);

            if (!_isMainPranamPerspective)
            {
                RotateCamera(
                    secondaryPitch,
                    secondaryYaw);
            }

            if (!Mathf.Approximately(
                    secondaryYaw,
                    0.0f))
            {
                _mapUnitBehavior?.RotateSubTrigger(
                    secondaryYaw);
            }
        }

        /// <summary>
        /// ユニットとカメラを指定された入力角度だけ回転します。
        /// </summary>
        private void RotateCamera(
            float pitchDelta,
            float yawDelta)
        {
            _yaw +=
                yawDelta;

            _pitch -=
                pitchDelta;

            _pitch =
                Mathf.Clamp(
                    _pitch,
                    _minimumPitch,
                    _maximumPitch);

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);

            ApplyCameraPitch();
        }

        /// <summary>
        /// MainとSubの視点切り替え入力を処理します。
        /// </summary>
        private void UpdatePerspectiveSwitch(
            UnitInputState state)
        {
            if (state.ShouldSwitchPerspective)
            {
                Transform targetTransform =
                    _isMainPranamPerspective
                        ? GetSubPranamTransform()
                        : GetMainPranamTransform();

                if (targetTransform == null)
                {
                    targetTransform =
                        _isMainPranamPerspective
                            ? _subPranamRoot?.transform
                            : _mainPranamRoot?.transform;
                }

                if (targetTransform != null)
                {
                    _targetYaw =
                        targetTransform.eulerAngles.y;

                    _isTurningPerspective =
                        true;
                }

                _isMainPranamPerspective =
                    !_isMainPranamPerspective;
            }

            if (_isTurningPerspective)
            {
                TurnPranamPerspective();
            }
        }

        /// <summary>
        /// ユニット本体を選択したPranamの方向へ滑らかに回転します。
        /// </summary>
        private void TurnPranamPerspective()
        {
            _yaw =
                Mathf.MoveTowardsAngle(
                    _yaw,
                    _targetYaw,
                    _perspectiveTurnSpeed *
                    Time.deltaTime);

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);

            if (Mathf.Abs(
                    Mathf.DeltaAngle(
                        _yaw,
                        _targetYaw)) >
                0.1f)
            {
                return;
            }

            _yaw =
                _targetYaw;

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);

            _isTurningPerspective =
                false;
        }

        /// <summary>
        /// 入力状態に応じてMainおよびSub Pranamを使用します。
        /// </summary>
        private void UsePranam(
            UnitInputState state)
        {
            if (_pranamManager == null)
            {
                return;
            }

            if (IsSniperAimLocked)
            {
                return;
            }

            bool shouldUseMain =
                state.IsPrimaryPressed ||
                state.IsPrimaryHeld &&
                _pranamManager.CanUseMainPranamHold;

            if (shouldUseMain)
            {
                _pranamManager.UseMainPranam();

                if (IsSniperAimLocked)
                {
                    return;
                }
            }

            bool shouldUseSub =
                state.IsSecondaryPressed ||
                state.IsSecondaryHeld &&
                _pranamManager.CanUseSubPranamHold;

            if (shouldUseSub)
            {
                _pranamManager.UseSubPranam();
            }

            if (state.IsPrimaryReleased)
            {
                _pranamManager.ReleaseMainPranam();
            }

            if (state.IsSecondaryReleased)
            {
                _pranamManager.ReleaseSubPranam();
            }
        }

        /// <summary>
        /// MainおよびSub Pranamの継続使用を解除します。
        /// </summary>
        private void ReleaseAllPranam()
        {
            if (_pranamManager == null)
            {
                return;
            }

            _pranamManager.ReleaseMainPranam();
            _pranamManager.ReleaseSubPranam();
        }

        /// <summary>
        /// 操作権限を持つユニットの入力と同期を更新します。
        /// </summary>
        private void UpdateAuthoritativeUnit(
            bool isLocalPlayerUnit)
        {
            BeginMicroPhaseIfNeeded(
                isLocalPlayerUnit);

            UnitInputState state =
                GetCurrentInputState();

            bool isBlockedByUi =
                isLocalPlayerUnit &&
                UnitManager.Instance?.IsAiSpectatorMode != true &&
                SettingsUIManager.Instance != null &&
                SettingsUIManager.Instance.IsOpen;

            if (isBlockedByUi)
            {
                if (!_wasBlockedByUi)
                {
                    ReleaseAllPranam();
                }
            }
            else
            {
                UsePranam(
                    state);

                if (!IsSniperViewLocked &&
                    !_isTurningPerspective)
                {
                    RotatePranamPerspective(
                        state);
                }

                if (!IsSniperAimLocked)
                {
                    UpdatePerspectiveSwitch(
                        state);
                }

                UpdateMoveSpeed(
                    state);
            }

            _wasBlockedByUi =
                isBlockedByUi;

#if !EOS_DISABLE
            TrySendEosAimState();
#endif

            RequestNextMigrationMove();
        }

        /// <summary>
        /// Micro Phase開始時のカメラ、行動ポイントおよびHUDを初期化します。
        /// </summary>
        private void BeginMicroPhaseIfNeeded(
            bool isLocalPlayerUnit)
        {
            if (_isMicroPhaseInitialized)
            {
                return;
            }

            _movementTurn = MatchManager.Instance != null ? MatchManager.Instance.CurrentTurn : 0;
            _movementRecovery.Reset();
            _lastRecoveryPosition = transform.position;
            _terrainMoveRetry = null;
            _hasFinalMovementPublished = false;
            _paidMovementDestination = null;
            ClearMigrationDetour();
            _movementType = MovementType.None;
            _movementProgress = 0.0f;
            _isDirectMove = false;
            _isMoveRequestPending = false;
            _unitStatus.SetMovable(false);
            SetProactiveness(
                _unitStatus.ActionPoint);

            _unitStatus.BeginMigrationExecution();

            if (isLocalPlayerUnit)
            {
                SwitchCamera(
                    true);

                HUDManager.Instance?.SetMapMode(
                    false);
            }

            _isMicroPhaseInitialized =
                true;
        }

        /// <summary>
        /// Micro Phase開始前に、前のユニット表現から残った
        /// 移動状態を初期化します。
        /// </summary>
        /// <remarks>
        /// <see cref="UnitStatus.MigrationPath"/>は保持します。
        /// SoloAiDirectorが設定した経路をMicro Phaseで実行するためです。
        /// </remarks>
        public void PrepareForMicroPhase()
        {
            FinishAutoEvasion();
            _nextAutoEvasionAt = 0.0f;
            _traversalMotor?.Reset();
            _restoredTraversalVelocity = Vector3.zero;
            _restoredTraversalAirborne = false;
            _restoredTraversalGravity = 0.0f;
            _restoredLandingPosition = Vector3.zero;
            _preparingShooterProjectiles.Clear();
            _aiDelayedLaunches.Clear();
            _aiDelayedLaunchHolds.Clear();
            _movementProgress = 0.0f;
            _paidMovementDestination = null;
            ClearMigrationDetour();
            _hasRemoteMovementPosition = false;
            _nextMovementPublishTime = 0.0f;
            _nextCoordinate =
                default;

            _towardPosition =
                default;

            _moveStartPosition =
                default;

            _velocity =
                Vector3.zero;

            _isDirectMove =
                false;

            _movementType =
                MovementType.None;

            _isMoveRequestPending =
                false;

            _isMicroPhaseInitialized =
                false;

            _unitStatus?.EndMigrationExecution(
                false);

            _unitStatus?.SetMovable(
                false);
        }

        /// <summary>
        /// Micro Phase外へ移行した際の表示と操作状態を終了します。
        /// </summary>
        private void EndMicroPhase()
        {
            if (!_isMicroPhaseInitialized)
            {
                return;
            }

            if (MatchPhaseManager.Instance == null ||
                MatchPhaseManager.Instance.CurrentPhase != MatchPhase.MacroTransition)
            {
                SwitchCamera(false);
            }

            FinalizeMicroMovement();
            ReleaseAllPranam();

            _isMicroPhaseInitialized =
                false;

            _wasBlockedByUi =
                false;

            _isMoveRequestPending =
                false;

            _unitStatus?.EndMigrationExecution(
                true);
        }

        /// <summary>
        /// 移動経路の次の座標への移動をネットワークへ要求します。
        /// </summary>
        private void RequestNextMigrationMove()
        {
            if (!PranaTactics.Tutorial.TutorialSession.AllowsMigration(this))
            {
                return;
            }

            if (_unitStatus == null ||
                            _unitBehavior == null ||
                            !CanAffordMovement() ||
                            IsMovementLocked ||
                            IsAirborne ||
                            _autoEvasionTarget.HasValue ||
                            IsHoldingAiLaunch ||
                            (_pranamManager != null && _pranamManager.HasActiveMeleeAttack) ||
                            _isDirectMove ||
                            _hasFinalMovementPublished ||
                            _isMoveRequestPending ||
                            _unitStatus.IsMovable ||
                            _unitStatus.MigrationPath == null ||
                            _unitStatus.MigrationPath.Count == 0)
            {
                return;
            }

            Vector2Int nextCoordinate =
                _unitStatus.MigrationPath[0];

            _isMoveRequestPending =
                true;

            if (UnitManager.Instance != null && UnitManager.Instance.HasMicroMovementAuthority)
            {
                _unitBehavior.ApplyLerpMoveToCoordinate(_unitStatus.TeamId, nextCoordinate.x, nextCoordinate.y);
            }
            else
            {
                _unitBehavior.LerpMoveToCoordinate(_unitStatus.TeamId, nextCoordinate.x, nextCoordinate.y);
            }
        }

        /// <summary>
        /// 個別の視認情報を維持し、味方全員の情報から対象表示を更新します。
        /// </summary>
        public void RefreshVisiblePlayer(MicroUnitBehavior target)
        {
            if (!TryGetEnemyTarget(target, out UnitBehavior targetUnit, out UnitStatus targetStatus))
            {
                return;
            }

            _unitStatus.AddVisiblePlayer(targetStatus.PlayerId);
            _unitBehavior.ReportStealthDetection(targetStatus.PlayerId);
            RefreshSharedVisibility(targetUnit, targetStatus.PlayerId);
        }

        /// <summary>
        /// 自分の視認対象へ追加し、チーム全体の視認状態を更新します。
        /// </summary>
        public void AddVisiblePlayer(MicroUnitBehavior target)
        {
            RefreshVisiblePlayer(target);
            LogVisibility($"Visible Enemy: PlayerId={target?.PlayerId() ?? -1}");
        }

        /// <summary>
        /// 自分の視認情報だけを解除し、他の味方が見ている間は対象表示を維持します。
        /// </summary>
        public void RemoveVisiblePlayer(MicroUnitBehavior target)
        {
            if (!TryGetEnemyTarget(target, out UnitBehavior targetUnit, out UnitStatus targetStatus))
            {
                return;
            }

            _unitStatus.RemoveVisiblePlayer(targetStatus.PlayerId);
            _unitBehavior.ReportStealthDetection(targetStatus.PlayerId, true);
            RefreshSharedVisibility(targetUnit, targetStatus.PlayerId);
            LogVisibility($"Lost Enemy: PlayerId={targetStatus.PlayerId}");
        }

        /// <summary>
        /// チーム共有状態を更新し、表示判断は対象ユニットのローカル観測チームへ委譲します。
        /// </summary>
        private void RefreshSharedVisibility(UnitBehavior targetUnit, int targetPlayerId)
        {
            if (UnitManager.Instance != null)
            {
                UnitManager.Instance.RefreshTeamVisibility(_unitStatus.TeamId, targetPlayerId);
            }
            else
            {
                targetUnit.RefreshStealthPresentation();
            }
        }

        /// <summary>
        /// 対象が敵ユニットであることを確認し、
        /// UnitBehaviorとUnitStatusを取得します。
        /// </summary>
        private bool TryGetEnemyTarget(
            MicroUnitBehavior target,
            out UnitBehavior targetUnit,
            out UnitStatus targetStatus)
        {
            targetUnit =
                null;

            targetStatus =
                null;

            if (target == null ||
                _unitStatus == null)
            {
                return false;
            }

            targetStatus =
                target.GetUnitStatus();

            if (targetStatus == null ||
                targetStatus.TeamId ==
                _unitStatus.TeamId)
            {
                return false;
            }

            targetUnit =
                target.GetUnitBehavior();

            return targetUnit != null;
        }

#if !EOS_DISABLE
        /// <summary>
        /// EOS照準同期コンポーネントを取得します。
        /// </summary>
        private void ResolveEosUnitNetwork()
        {
            if (_eosUnitNetwork != null)
            {
                return;
            }

            if (_unitBehavior != null)
            {
                _eosUnitNetwork =
                    _unitBehavior.GetComponent<EosUnitNetwork>();
            }

            if (_eosUnitNetwork == null)
            {
                _eosUnitNetwork =
                    GetComponentInParent<EosUnitNetwork>();
            }
        }

        /// <summary>
        /// 必要な場合にEOSへ現在の照準状態を送信します。
        /// </summary>
        private void TrySendEosAimState()
        {
            GameFlowManager gameFlowManager =
                GameFlowManager.Instance;

            if (gameFlowManager != null &&
                gameFlowManager.IsSoloPlay)
            {
                return;
            }

            if (NetworkModeUtility.CurrentMode !=
                NetworkMode.Eos)
            {
                return;
            }

            ResolveEosUnitNetwork();

            if (_eosUnitNetwork == null)
            {
                return;
            }

            Transform mainPranam =
                GetMainPranamTransform();

            Transform subPranam =
                GetSubPranamTransform();

            if (mainPranam == null ||
                subPranam == null)
            {
                return;
            }

            float currentTime =
                Time.unscaledTime;

            if (_hasSentAimState &&
                currentTime -
                _lastAimSendTime <
                k_AimSendInterval)
            {
                return;
            }

            float unitYaw =
                transform.eulerAngles.y;

            float mainYaw =
                mainPranam.eulerAngles.y;

            float subYaw =
                subPranam.eulerAngles.y;

            bool hasAngleChanged =
                !_hasSentAimState ||
                HasAngleChanged(
                    _lastSentUnitYaw,
                    unitYaw) ||
                HasAngleChanged(
                    _lastSentPitch,
                    _pitch) ||
                HasAngleChanged(
                    _lastSentMainYaw,
                    mainYaw) ||
                HasAngleChanged(
                    _lastSentSubYaw,
                    subYaw);

            bool hasPerspectiveChanged =
                !_hasSentAimState ||
                _lastSentIsMainPranamPerspective !=
                _isMainPranamPerspective;

            bool heartbeatElapsed =
                !_hasSentAimState ||
                currentTime -
                _lastAimSendTime >=
                k_AimHeartbeatInterval;

            if (!hasAngleChanged &&
                !hasPerspectiveChanged &&
                !heartbeatElapsed)
            {
                return;
            }

            _eosUnitNetwork.SendAimState(
                unitYaw,
                _pitch,
                mainYaw,
                subYaw,
                _isMainPranamPerspective);

            _lastSentUnitYaw =
                unitYaw;

            _lastSentPitch =
                _pitch;

            _lastSentMainYaw =
                mainYaw;

            _lastSentSubYaw =
                subYaw;

            _lastSentIsMainPranamPerspective =
                _isMainPranamPerspective;

            _lastAimSendTime =
                currentTime;

            _hasSentAimState =
                true;
        }
#endif

        /// <summary>
        /// ネットワークから受信した照準状態を補間して表示します。
        /// </summary>
        private void ApplyRemoteAimInterpolation()
        {
            float interpolationAmount =
                k_AimInterpolationSpeed *
                Time.deltaTime;

            _yaw =
                Mathf.LerpAngle(
                    _yaw,
                    _networkYaw,
                    interpolationAmount);

            _pitch =
                Mathf.LerpAngle(
                    _pitch,
                    _networkPitch,
                    interpolationAmount);

            _pitch =
                Mathf.Clamp(
                    _pitch,
                    _minimumPitch,
                    _maximumPitch);

            transform.rotation =
                Quaternion.Euler(
                    0.0f,
                    _yaw,
                    0.0f);

            ApplyCameraPitch();

            Transform mainPranam =
                GetMainPranamTransform();

            if (mainPranam != null)
            {
                SetWorldYaw(
                    mainPranam,
                    Mathf.LerpAngle(
                        mainPranam.eulerAngles.y,
                        _networkMainYaw,
                        interpolationAmount));
            }

            Transform subPranam =
                GetSubPranamTransform();

            if (subPranam != null)
            {
                SetWorldYaw(
                    subPranam,
                    Mathf.LerpAngle(
                        subPranam.eulerAngles.y,
                        _networkSubYaw,
                        interpolationAmount));
            }

            _isMainPranamPerspective =
                _networkIsMainPranamPerspective;
        }

        /// <summary>
        /// 現在のTransform状態からネットワーク照準値を初期化します。
        /// </summary>
        private void InitializeNetworkAimState()
        {
            _yaw =
                transform.eulerAngles.y;

            _networkYaw =
                _yaw;

            _pitch =
                Mathf.Clamp(
                    _pitch,
                    _minimumPitch,
                    _maximumPitch);

            _networkPitch =
                _pitch;

            _networkMainYaw =
                GetTransformWorldYaw(
                    GetMainPranamTransform(),
                    _yaw);

            _networkSubYaw =
                GetTransformWorldYaw(
                    GetSubPranamTransform(),
                    _yaw);

            _networkIsMainPranamPerspective =
                _isMainPranamPerspective;
        }

        /// <summary>
        /// 視認可能なUnitの位置に独立した撃破演出を生成します。
        /// </summary>
        private void ShowEliminationEffect()
        {
            UnitManager manager = UnitManager.Instance;
            UnitEliminationProfile profile = GameDataRepository.Instance?.GetUnitData()?.EliminationProfile;
            if (manager == null || _unitStatus == null || profile == null)
            {
                return;
            }

            int observerTeamId = manager.GetTeamId(manager.ControlledUnitId);
            int targetTeamId = manager.GetTeamId(_unitStatus.PlayerId);
            if (observerTeamId < 0 ||
                (observerTeamId != targetTeamId &&
                 !manager.IsUnitVisibleToTeam(observerTeamId, _unitStatus.PlayerId)))
            {
                return;
            }

            Vector3 center = transform.position;
            bool hasBounds = false;
            Bounds bounds = default;
            if (Model != null)
            {
                foreach (Renderer renderer in Model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                    {
                        continue;
                    }

                    if (hasBounds)
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                    else
                    {
                        bounds = renderer.bounds;
                        hasBounds = true;
                    }
                }
            }

            if (hasBounds)
            {
                center = bounds.center;
            }

            UnitEliminationEffect.Spawn(profile, center, gameObject.scene);
        }

        /// <summary>
        /// 操作引き継ぎ後に再スポーンを要求し、撃破Unitを削除します。
        /// </summary>
        public void CompleteElimination()
        {
            if (!_isDead || _unitBehavior == null || _unitStatus == null)
            {
                return;
            }

            UnitManager manager = UnitManager.Instance;
            if (manager != null && manager.ControlledUnitId == _unitStatus.PlayerId)
            {
                BoardManager.Instance?.GetMinimapCameraObject()?.SetActive(true);
            }

            RespawnBot respawnBot = _unitBehavior.GetComponent<RespawnBot>();
            if (respawnBot != null && respawnBot.isActiveAndEnabled && respawnBot.TryRequestRespawn())
            {
                return;
            }

            manager?.UnregisterUnit(_unitStatus.PlayerId);
            Destroy(_unitBehavior.gameObject);
        }

        /// <summary>
        /// カメラへ現在の垂直回転角度を適用します。
        /// </summary>
        private void ApplyCameraPitch()
        {
            if (UnitCamera == null)
            {
                return;
            }

            UnitCamera.transform.localRotation =
                Quaternion.Euler(
                    _pitch,
                    0.0f,
                    0.0f);
        }

        /// <summary>
        /// 指定されたTransformのワールド水平角度を設定します。
        /// </summary>
        private static void SetWorldYaw(
            Transform target,
            float yaw)
        {
            if (target == null)
            {
                return;
            }

            Vector3 eulerAngles =
                target.eulerAngles;

            eulerAngles.y =
                yaw;

            target.eulerAngles =
                eulerAngles;
        }

        /// <summary>
        /// Transformが存在する場合は水平角度を返し、
        /// 存在しない場合は既定値を返します。
        /// </summary>
        private static float GetTransformWorldYaw(
            Transform target,
            float fallbackYaw)
        {
            return target != null
                ? target.eulerAngles.y
                : fallbackYaw;
        }

#if !EOS_DISABLE
        /// <summary>
        /// 2つの角度差が送信閾値以上か判定します。
        /// </summary>
        private static bool HasAngleChanged(
            float previous,
            float current)
        {
            return Mathf.Abs(
                    Mathf.DeltaAngle(
                        previous,
                        current)) >=
                k_AimAngleThreshold;
        }
#endif

        /// <summary>
        /// 視認状態の変更内容を必要に応じてログへ出力します。
        /// </summary>
        private void LogVisibility(
            string message)
        {
            if (_enableDebugLogging)
            {
                Debug.Log(
                    $"{nameof(MicroUnitBehavior)}: {message}",
                    this);
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// Inspectorに設定された参照と移動・照準値を検証します。
        /// </summary>
        private void OnValidate()
        {
            _minimumPitch =
                Mathf.Clamp(
                    _minimumPitch,
                    -89.0f,
                    0.0f);

            _maximumPitch =
                Mathf.Clamp(
                    _maximumPitch,
                    0.0f,
                    89.0f);

            if (_minimumPitch >
                _maximumPitch)
            {
                _minimumPitch =
                    _maximumPitch;
            }

            _perspectiveTurnSpeed =
                Mathf.Max(
                    1.0f,
                    _perspectiveTurnSpeed);


            _jumpHeight =
                Mathf.Max(
                    0.0f,
                    _jumpHeight);

        }
#endif
    }
}
