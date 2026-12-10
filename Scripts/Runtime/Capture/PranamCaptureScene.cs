#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.Board;
using PranaTactics.Board.Networking.Local;
using PranaTactics.Controls;
using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.UI;
using PranaTactics.UI.Gameplay;
using PranaTactics.UI.Screens;
using PranaTactics.UI.Screens.PranamProfile;
using PranaTactics.Unit;
using PranaTactics.Unit.Networking.Local;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 兵装を選んで実戦の攻撃・防御・罠を操作できる単独撮影シーンを起動します。
    /// </summary>
    [DefaultExecutionOrder(-31900)]
    [DisallowMultipleComponent]
    public sealed class PranamCaptureScene : MonoBehaviour
    {
        /// <summary>
        /// 通常ゲームと共有する命中・撃破確認音の設定です。
        /// </summary>
        [SerializeField]
        private CombatFeedbackProfile _combatFeedbackProfile;

        /// <summary>
        /// ビルドにも保持する半透明壁のマテリアルです。
        /// </summary>
        [SerializeField]
        private Material _wallMaterial;

        /// <summary>
        /// 撮影フィールドと同じメッシュ・表面を壁へ使用するPrefabです。
        /// </summary>
        [SerializeField]
        private GameObject _fieldPrefab;

        /// <summary>
        /// 通常ゲームと共通の道路マテリアルを持つ、撮影シーン内の地面です。
        /// </summary>
        [SerializeField]
        private MeshRenderer _fieldRenderer;

        /// <summary>
        /// 通常ゲームの建物と共有するマテリアルです。
        /// </summary>
        [SerializeField]
        private Material _buildingMaterial;

        /// <summary>
        /// ホッパーの経路指定と登坂を撮影する建物付きボードです。
        /// </summary>
        [SerializeField]
        private BoardData _hopperBoardData;

        /// <summary>
        /// 他の兵装へ戻した際に復元する平地ボードです。
        /// </summary>
        private BoardData _flatBoardData;

        /// <summary>
        /// 撮影中に生成した常駐サービスです。
        /// </summary>
        private readonly List<GameObject> _services = new();

        /// <summary>
        /// 兵装とキャラクターの選択および準備パネルです。
        /// </summary>
        private readonly PranamCaptureSelection _selection = new();

        /// <summary>
        /// 視点に関係なく攻撃者へ渡すプレイヤー入力です。
        /// </summary>
        private readonly PranamCaptureInput _playerInput = new();

        /// <summary>
        /// 実演開始後に防御入力を出す敵用入力です。
        /// </summary>
        private readonly EnemyInput _enemyInput = new();

        /// <summary>
        /// 現在の攻撃者と敵です。
        /// </summary>
        private UnitBehavior _attacker;
        private UnitBehavior _enemy;

        /// <summary>
        /// 配置・壁と視点の管理です。
        /// </summary>
        private PranamCaptureStage _stage;
        private PranamCaptureCamera _camera;
        private PranamCaptureOrbit _orbit;
        private readonly PranamCaptureUiVisibility _ui = new();
        private SniperScopeController _scope;
        private float _attackRange;
        private bool _manualEnemyMovement;
        private bool _showFullMap;

        /// <summary>
        /// 現在の試行で選択した兵装です。
        /// </summary>
        private PranamData _activeWeapon;

        /// <summary>
        /// 初期化済みのボードと通常UIのキャンバスです。
        /// </summary>
        private BoardManager _board;
        private Canvas[] _canvases = Array.Empty<Canvas>();

        /// <summary>
        /// ミニマップ用カメラです。
        /// </summary>
        private Camera _mapCamera;

        /// <summary>
        /// 今回適用した罠への進入速度です。
        /// </summary>
        private float _trialEnemySpeed;
        private float _trapFinalSpeed;
        private bool _trapFinalApproachStarted;

        /// <summary>
        /// 初期状態から存在するルートを保持し、試行の残留VFXだけを破棄します。
        /// </summary>
        private HashSet<GameObject> _initialRoots;

        /// <summary>
        /// 準備、試行開始、表示と初期化の状態です。
        /// </summary>
        private bool _showSetup = true;
        private bool _showMap = true;
        private bool _ready;
        private bool _busy;
        private bool _started;
        private bool _hasFired;
        private string _status = "Loading...";

        /// <summary>
        /// このシーンが単独起動に成功した場合だけ共有状態を片付けます。
        /// </summary>
        private bool _ownsRuntime;

        /// <summary>
        /// 撮影開始前のゲーム時間と音声の状態です。
        /// </summary>
        private float _previousTimeScale;
        private bool _previousAudioPause;

        /// <summary>
        /// 六角形の隣接座標です。
        /// </summary>
        private static readonly Vector2Int[] s_offsets =
        {
            new Vector2Int(0, -2), new Vector2Int(-1, -1), new Vector2Int(1, -1),
            new Vector2Int(-1, 1), new Vector2Int(1, 1), new Vector2Int(0, 2)
        };

        /// <summary>
        /// 通常試合の自動開始を止め、単独起動に必要なサービスを生成します。
        /// </summary>
        private void Awake()
        {
            if (GameFlowManager.Instance != null || GameDataRepository.Instance != null || SoundManager.Instance != null)
            {
                _status = "Open PranamCaptureScene alone before entering Play mode.";
                enabled = false;
                Debug.LogError(_status, this);
                return;
            }

            foreach (MatchManager match in FindObjectsByType<MatchManager>(FindObjectsInactive.Include))
            {
                if (match.gameObject.scene == gameObject.scene)
                {
                    match.enabled = false;
                }
            }

            foreach (GameplayUiSceneLoader loader in FindObjectsByType<GameplayUiSceneLoader>(FindObjectsInactive.Include))
            {
                if (loader.gameObject.scene == gameObject.scene)
                {
                    loader.enabled = false;
                }
            }

            _ownsRuntime = true;
            _previousTimeScale = Time.timeScale;
            _previousAudioPause = AudioListener.pause;
            if (UIManager.Instance == null)
            {
                CreateService<UIManager>();
            }

            GameFlowManager flow = CreateService<GameFlowManager>();
            flow.enabled = false;
            flow.SetSoloPlayState(true);
            CreateService<GameDataRepository>();
            CreateService<SoundManager>().ConfigureCombatFeedback(_combatFeedbackProfile);
            Time.timeScale = 1.0f;
            AudioListener.pause = false;
        }

        /// <summary>
        /// このシーンだけが所有するサービスを作成します。
        /// </summary>
        private T CreateService<T>() where T : Component
        {
            var owner = new GameObject("Pranam Capture " + typeof(T).Name);
            _services.Add(owner);
            return owner.AddComponent<T>();
        }

        /// <summary>
        /// 共通UI、兵装カタログと平地ボードを準備します。
        /// </summary>
        private async void Start()
        {
            if (!enabled)
            {
                return;
            }

            try
            {
                CancellationToken token = destroyCancellationToken;
                float deadline = Time.realtimeSinceStartup + 60.0f;
                while (!GameDataRepository.Instance.IsLoaded)
                {
                    if (GameDataRepository.Instance.InitializationError != null)
                    {
                        throw GameDataRepository.Instance.InitializationError;
                    }

                    CheckDeadline(deadline);
                    await Awaitable.NextFrameAsync(token);
                }

                await GameplayUiSceneLoader.EnsureLoadedAsync(token);
                if (SettingsUIManager.Instance != null)
                {
                    SettingsUIManager.Instance.enabled = false;
                }
                _canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
                _board = BoardManager.Instance;
                if (_board == null || UnitManager.Instance == null || MatchPhaseManager.Instance == null || InputManager.Instance == null)
                {
                    throw new InvalidOperationException("撮影に必要なBoard、Unit、Phase、InputのManagerがありません。");
                }

                LocalBoardNetwork network = _board.GetComponent<LocalBoardNetwork>();
                _board.Initialize(network != null ? network : _board.gameObject.AddComponent<LocalBoardNetwork>());
                _flatBoardData = GameDataRepository.Instance.GetBoardData();
                _board.CreateBoard();
                _stage = new PranamCaptureStage(_board);
                _selection.Load(Resources.Load<PranamProfileRegistry>(PranamProfileRegistry.ResourcePath),
                    GameDataRepository.Instance.GetCharactersData());
                _mapCamera = _board.GetMinimapCameraObject().GetComponent<Camera>();
                if (PranamUIManager.Instance != null)
                {
                    PranamUIManager.Instance.Initialize(new BattlePranamSelector(InputManager.Instance.InputContext,
                        () => Settings.SettingsManager.Current.Controls));
                }

                InputManager.Instance.SetInputSource(_playerInput);
                SoundManager.Instance.StopBGM();
                _initialRoots = new HashSet<GameObject>(gameObject.scene.GetRootGameObjects());
                _ready = true;
                await ResetTrialAsync();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>
        /// 前の試行を破棄し、選択装備・距離・キャラクターで初期状態を再生成します。
        /// </summary>
        private async Awaitable ResetTrialAsync()
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            _playerInput.IsBlocked = true;
            Time.timeScale = 1.0f;
            try
            {
                bool enemyView = _camera != null && _camera.IsEnemyView;
                RemoveTrial();
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                _activeWeapon = _selection.SelectedWeapon;
                await PrepareTerrainAsync();
                _stage.ConfigureField(_fieldRenderer);
                if (_activeWeapon is HopperPranamData)
                {
                    _stage.CreateHopperBuildings(_fieldPrefab, _buildingMaterial, transform);
                }
                _stage.RefreshPresentation(_fieldRenderer, transform);
                Physics.SyncTransforms();
                _trialEnemySpeed = _selection.EnemySpeed;
                PranamData attack = _selection.AttackerWeapon;
                PranamData enemyWeapon = _selection.EnemyWeapon;
                var players = new List<PlayerInfo>
                {
                    new PlayerInfo { PlayerId = 0, TeamId = 0, CharacterName = _selection.AttackerCharacter, Coordinate = _stage.AttackerCell },
                    new PlayerInfo { PlayerId = 1, TeamId = 1, CharacterName = _selection.EnemyCharacter, Coordinate = _stage.TrapCell }
                };
                var service = new LocalPlayerService();
                service.Initialize(0, players, false);
                UnitManager.Instance.Initialize(service, new PranamCaptureUnitFactory(attack, enemyWeapon));
                MatchPhaseManager.Instance.ChangePhase(MatchPhase.Micro);
                _attacker = CreateActor(players[0]);
                _enemy = CreateActor(players[1]);
                if (PranamCaptureSelection.IsObscura(_activeWeapon) || _activeWeapon is EnhancedRadarPranamData)
                {
                    _enemy.SetCaptureStealthObserver(_attacker);
                }
                _attacker.MicroUnitBehavior.SetUnitInput(_playerInput);
                _enemy.MicroUnitBehavior.SetUnitInput(_enemyInput);
                await WaitForWeaponsAsync(_attacker);
                await WaitForWeaponsAsync(_enemy);
                PrepareActor(_attacker);
                PrepareActor(_enemy);
                ConfigureEnemySpecials(false);
                PranamBase weapon = _attacker.TacticalMapUnitBehavior.GetMainPranamTransform().GetChild(0).GetComponent<PranamBase>();
                float range = _activeWeapon is EnhancedRadarPranamData radar ? radar.Radius
                    : weapon != null ? weapon.GetAttackRangeRadius() : 0.0f;
                if (PranamCaptureSelection.IsScutum(_activeWeapon))
                {
                    PranamBase enemyAttack = _enemy.TacticalMapUnitBehavior.GetMainPranamTransform().GetChild(0).GetComponent<PranamBase>();
                    range = enemyAttack != null ? enemyAttack.GetAttackRangeRadius() : 0.0f;
                }
                _attackRange = range;
                Vector2Int target = _stage.FindTargetCell(_activeWeapon, range, _selection.RangeRatio);
                _enemy.ApplyTeleportMoveToCoordinate(target.x, target.y);
                if (_activeWeapon is TrapperPranamData selectedTrap)
                {
                    Vector2Int observer = _stage.GetTrapObserverCell(selectedTrap);
                    _attacker.ApplyTeleportMoveToCoordinate(observer.x, observer.y);
                }
                AimAt(_attacker, _enemy);
                AimAt(_enemy, _attacker);
                _camera = new PranamCaptureCamera(_attacker.MicroUnitBehavior.UnitCamera, transform)
                {
                    IsEnemyView = enemyView
                };
                _camera.Follow(_attacker, _enemy);
                _canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
                _scope = _attacker.MicroUnitBehavior.GetComponentInChildren<SniperScopeController>(true);
                if (PranamCaptureSelection.IsArcus(_activeWeapon))
                {
                    _stage.CreateWall(_attacker.MicroUnitBehavior.transform.position, _enemy.MicroUnitBehavior.transform.position,
                        _wallMaterial, _fieldPrefab, transform);
                }

                if (_activeWeapon is HopperPranamData)
                {
                    BeginHopperPlanning();
                }
                else if (_activeWeapon is AcceleratePranamData)
                {
                    _stage.CreateMovementMarkers(_wallMaterial, transform);
                    AimAlongCourse();
                }

                _playerInput.IsTrap = _activeWeapon is TrapperPranamData;
                float distance = Vector3.Distance(_attacker.MicroUnitBehavior.transform.position, _enemy.MicroUnitBehavior.transform.position);
                _status = _activeWeapon is HopperPranamData
                    ? "Ready: Hopper | Macro: click a building to plan a route | F8: execute in Micro | F7: reset planning"
                    : _activeWeapon is AcceleratePranamData
                        ? "Ready: Accelerate | F8: accelerate along the flat course | WASD + LMB: manual trial | F7: reset"
                        : $"Ready: {_activeWeapon.DisplayName} | Distance {distance:0.0} | Range {range:0.0}";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                RemoveTrial();
                Fail(exception);
            }
            finally
            {
                _busy = false;
                _playerInput.IsBlocked = _showSetup || _attacker == null;
                Time.timeScale = _showSetup ? 0.0f : 1.0f;
            }
        }

        /// <summary>
        /// 建物付きボードと平地を切り替え、破棄待ちの古い当たり判定を残しません。
        /// </summary>
        private async Awaitable PrepareTerrainAsync()
        {
            BoardData desired = _activeWeapon is HopperPranamData ? _hopperBoardData : _flatBoardData;
            if (desired == null)
            {
                throw new InvalidOperationException("ホッパー撮影用のボードデータが設定されていません。");
            }
            if (GameDataRepository.Instance.GetBoardData() != desired)
            {
                _board.Initialize(_board.GetComponent<LocalBoardNetwork>(), desired);
                _board.CreateBoard();
                await Awaitable.NextFrameAsync(destroyCancellationToken);
                Physics.SyncTransforms();
            }
        }

        /// <summary>
        /// 実戦のマクロ経路編集を開始し、ミクロで実行する経路をプレイヤーに指定させます。
        /// </summary>
        private void BeginHopperPlanning()
        {
            _camera.IsEnemyView = false;
            _playerInput.IsPlanning = true;
            _playerInput.IsEnemyView = false;
            _attacker.Status.ClearMigrationPath();
            _attacker.MacroUnitBehavior.PrepareForMacroPlanning();
            MatchPhaseManager.Instance.MacroPlanning = new MacroPlanningSession(null, 0);
            MatchPhaseManager.Instance.ChangePhase(MatchPhase.Macro);
        }

        /// <summary>
        /// 経路編集の完了後にだけ、指定した経路を保って実際のミクロ移動へ移行します。
        /// </summary>
        private bool TryStartHopperMovement()
        {
            if (!_attacker.MacroUnitBehavior.CanEditPath || _attacker.Status.MigrationPath.Count == 0)
            {
                _status = "Hopper: finish adding a route to a building in Macro, then press F8.";
                _showSetup = true;
                Time.timeScale = 0.0f;
                return false;
            }
            var path = new List<Vector2Int>(_attacker.Status.MigrationPath);
            _attacker.ApplyTeleportMoveToCoordinate(_stage.AttackerCell.x, _stage.AttackerCell.y);
            _attacker.Status.SetMigrationPath(path);
            PrepareActor(_attacker);
            MatchPhaseManager.Instance.MacroPlanning = null;
            MatchPhaseManager.Instance.ChangePhase(MatchPhase.Micro);
            _playerInput.IsPlanning = false;
            Vector3 direction = _board.GetMicroPhaseHexCellPosition(path[0].x, path[0].y) -
                _attacker.MicroUnitBehavior.transform.position;
            _attacker.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            return true;
        }

        /// <summary>
        /// 加速コースの進行方向へ攻撃者の視点を揃えます。
        /// </summary>
        private void AimAlongCourse()
        {
            Vector2Int next = PranamCapturePath.CreateAccelerationCourse(_stage.AttackerCell)[0];
            Vector3 direction = _board.GetMicroPhaseHexCellPosition(next.x, next.y) -
                _attacker.MicroUnitBehavior.transform.position;
            _attacker.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            _attacker.MicroUnitBehavior.SetPitch(0.0f);
        }

        /// <summary>
        /// 指定プレイヤーのユニットを通常の管理表へ登録して生成します。
        /// </summary>
        private static UnitBehavior CreateActor(PlayerInfo player)
        {
            return UnitManager.Instance.CreateUnit(new UnitInitializeData
            {
                OwnerId = player.PlayerId,
                TeamId = player.TeamId,
                LocalTeamId = 0,
                CharacterName = player.CharacterName,
                StartCoordinate = player.Coordinate
            }) ?? throw new InvalidOperationException("撮影Unitを生成できません。");
        }

        /// <summary>
        /// 非同期の兵装初期化を状態取得だけで待機します。
        /// </summary>
        private async Awaitable WaitForWeaponsAsync(UnitBehavior unit)
        {
            float deadline = Time.realtimeSinceStartup + 30.0f;
            while (!unit.TacticalMapUnitBehavior.IsPranamInitialized)
            {
                if (unit.TacticalMapUnitBehavior.HasPranamInitializationFailed)
                {
                    throw new InvalidOperationException("撮影Unitの兵装初期化に失敗しました。");
                }

                CheckDeadline(deadline);
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
        }

        /// <summary>
        /// 通常のミクロ処理を開始し、撮影中の行動力切れを防ぎます。
        /// </summary>
        private static void PrepareActor(UnitBehavior unit)
        {
            unit.MicroUnitBehavior.PrepareForMicroPhase();
            unit.Status.SetActionPoint(100000);
            unit.MicroUnitBehavior.SetProactiveness(100000);
            unit.ShowBodyForCapture();
        }

        /// <summary>
        /// レーダー撮影では準備時から敵の隠密を有効にし、その他は演出開始に合わせて使用します。
        /// </summary>
        private void ConfigureEnemySpecials(bool started)
        {
            bool isScutum = PranamCaptureSelection.IsScutum(_activeWeapon);
            _playerInput.IsDefending = started && isScutum;
            _enemyInput.IsUsingWeapon = started && _activeWeapon is DefencePranamData;
            bool shouldUseStealth = started || _activeWeapon is EnhancedRadarPranamData ||
                PranamCaptureSelection.IsObscura(_activeWeapon);
            foreach (Obscura obscura in _enemy.TacticalMapUnitBehavior.GetComponentsInChildren<Obscura>(true))
            {
                obscura.SetAutomaticActivationAllowed(shouldUseStealth);
                if (shouldUseStealth)
                {
                    obscura.UsePranam();
                }
            }
        }

        /// <summary>
        /// 敵の実演を一度だけ開始し、罠は固定マスへ配置します。
        /// </summary>
        private void StartSequence()
        {
            if (_started || _busy || _attacker == null || _enemy == null)
            {
                return;
            }

            try
            {
                if (_activeWeapon is HopperPranamData && !TryStartHopperMovement())
                {
                    return;
                }
                if (_activeWeapon is AcceleratePranamData)
                {
                    Accelerate accelerate = _attacker.TacticalMapUnitBehavior.GetComponentInChildren<Accelerate>(true);
                    if (accelerate == null || !accelerate.CanActivate())
                    {
                        return;
                    }
                    _attacker.Status.ClearMigrationPath();
                    _attacker.MicroUnitBehavior.BlockMovement();
                    _attacker.ApplyTeleportMoveToCoordinate(_stage.AttackerCell.x, _stage.AttackerCell.y);
                    accelerate.UsePranam();
                    AimAlongCourse();
                    _attacker.Status.SetMigrationPath(PranamCapturePath.CreateAccelerationCourse(_stage.AttackerCell));
                    _attacker.Status.BeginMigrationExecution();
                }
                ConfigureEnemySpecials(true);
                if (_activeWeapon is TrapperPranamData trap)
                {
                    if (!_board.Traps.TryPlacePreviewTrap(trap, _stage.TrapCell, 0))
                    {
                        throw new InvalidOperationException("固定マスへ罠を設置できません。");
                    }

                    List<Vector2Int> path = _stage.CreateTrapPath(trap);
                    path.RemoveAt(0);
                    _trapFinalSpeed = _trialEnemySpeed;
                    if ((trap is StealthBreakTrapperPranamData || trap is ExplosiveTrapperPranamData) && trap.ActivationDelay > 0.0f)
                    {
                        Vector2Int entry = new Vector2Int(_stage.TrapCell.x, _stage.TrapCell.y - trap.TriggerRange * 2);
                        float distance = Vector3.Distance(_board.GetMicroPhaseHexCellPosition(entry.x, entry.y),
                            _board.GetMicroPhaseHexCellPosition(_stage.TrapCell.x, _stage.TrapCell.y));
                        float minimumSpeed = trap is StealthBreakTrapperPranamData acies
                            ? Mathf.Max(0.0f, distance - acies.EffectRadius * 0.5f) / trap.ActivationDelay
                            : distance / trap.ActivationDelay * 1.2f;
                        _trapFinalSpeed = Mathf.Max(_trialEnemySpeed, minimumSpeed);
                    }
                    SetEnemySpeed(_trialEnemySpeed);
                    _enemy.Status.SetMigrationPath(path);
                    _enemy.Status.BeginMigrationExecution();
                }

                if (PranamCaptureSelection.IsCaptare(_activeWeapon))
                {
                    _enemy.Status.SetDashMoveSpeed(_trialEnemySpeed);
                    _orbit = new PranamCaptureOrbit(_enemy, _attacker.MicroUnitBehavior.transform.position,
                        _attackRange, _trialEnemySpeed);
                }

                _started = true;
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>
        /// 視点と武器の向きを対象へ合わせます。
        /// </summary>
        private static void AimAt(UnitBehavior actor, UnitBehavior target)
        {
            Vector3 direction = target.MicroUnitBehavior.transform.position - actor.MicroUnitBehavior.transform.position;
            actor.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            actor.MicroUnitBehavior.SetPitch(0.0f);
        }

        /// <summary>
        /// 敵の通常・歩行・直接移動に同じ撮影速度を適用します。
        /// </summary>
        private void SetEnemySpeed(float speed)
        {
            _enemy.Status.SetMoveSpeed(speed);
            _enemy.Status.SetWalkMoveSpeed(speed);
            _enemy.Status.SetDashMoveSpeed(speed);
            _enemy.Status.SetCurrentMoveSpeed(speed);
        }

        /// <summary>
        /// 撮影用キーを処理し、操作対象を変えずに移動と敵の実演を更新します。
        /// </summary>
        private void Update()
        {
            MacroPlanningSession planning = MatchPhaseManager.Instance?.MacroPlanning;
            if (planning != null)
            {
                planning.IsPlanningConfirmationOpen = _showSetup || _busy;
            }
            if (_attacker != null && (_showSetup || _busy))
            {
                _attacker.MacroUnitBehavior.BlockPlanningInputForCurrentFrame();
            }
            if (!_ready || _busy)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.F1))
            {
                _showSetup = !_showSetup;
                _playerInput.IsBlocked = _showSetup || _attacker == null;
                Time.timeScale = _showSetup ? 0.0f : 1.0f;
                if (planning != null)
                {
                    planning.IsPlanningConfirmationOpen = _showSetup;
                }
            }

            if (Input.GetKeyDown(KeyCode.F6))
            {
                _showMap = !_showMap;
            }

            if (Input.GetKeyDown(KeyCode.F7))
            {
                _ = ResetTrialAsync();
                return;
            }

            if (!_showSetup && Input.GetKeyDown(KeyCode.F8))
            {
                StartSequence();
            }

            bool isPlanning = _playerInput.IsPlanning;
            if (_camera != null && !isPlanning && Input.GetKeyDown(KeyCode.V))
            {
                _camera.IsEnemyView = !_camera.IsEnemyView;
                if (_camera.IsEnemyView && _attacker != null &&
                    _activeWeapon is not HopperPranamData && _activeWeapon is not AcceleratePranamData)
                {
                    _attacker.Status.ClearMigrationPath();
                    _attacker.MicroUnitBehavior.BlockMovement();
                }
            }

            bool enemyView = _camera != null && _camera.IsEnemyView;
            _playerInput.IsEnemyView = enemyView;
            if (!isPlanning && !_showSetup && KeyboardBindingInput.IsPressed(Settings.SettingsManager.Current.Controls.MapKey))
            {
                _showFullMap = !_showFullMap;
                _attacker?.TacticalMapUnitBehavior.SetMapMode(_showFullMap);
            }
            _playerInput.IsBlocked = _showSetup || _showFullMap || _attacker == null;
            _enemyInput.IsViewControlled = enemyView && !_showSetup && !_showFullMap && Application.isFocused;

            if (!_showSetup && !_showFullMap && !_started && PranamCaptureSelection.IsCaptare(_activeWeapon) && Input.GetMouseButtonDown(0))
            {
                StartSequence();
            }

            if (!isPlanning && !_showSetup && !_showFullMap && Application.isFocused && _attacker != null && _attacker.Status.IsAlive)
            {
                if (enemyView)
                {
                    if (_activeWeapon is not HopperPranamData && _activeWeapon is not AcceleratePranamData &&
                        _activeWeapon is not EnhancedRadarPranamData && !PranamCaptureSelection.IsObscura(_activeWeapon) &&
                        !_attacker.MicroUnitBehavior.IsSniperAimLocked && _enemy != null && _enemy.Status.IsAlive)
                    {
                        AimAt(_attacker, _enemy);
                    }
                    MoveActor(_enemy, true);
                }
                else
                {
                    MoveActor(_attacker, false);
                }
            }

            if (_started && !_manualEnemyMovement && !_showSetup)
            {
                _orbit?.Tick();
                if (!_trapFinalApproachStarted && _enemy != null && _enemy.Status.IsAlive &&
                    _activeWeapon is TrapperPranamData trap && _trapFinalSpeed > _trialEnemySpeed &&
                    BoardTrapRegistry.GetHexDistance(_stage.TrapCell, _enemy.MicroUnitBehavior.GetCurrentCoordinate()) <= trap.TriggerRange)
                {
                    SetEnemySpeed(_trapFinalSpeed);
                    _trapFinalApproachStarted = true;
                }
            }

            if (_enemy != null && _enemy.Status.IsAlive && _started && !enemyView)
            {
                if (_activeWeapon is TrapperPranamData && _enemy.Status.MigrationPath.Count > 0)
                {
                    Vector2Int next = _enemy.Status.MigrationPath[0];
                    Vector3 direction = _board.GetMicroPhaseHexCellPosition(next.x, next.y) - _enemy.MicroUnitBehavior.transform.position;
                    _enemy.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
                }
                else
                {
                    AimAt(_enemy, _attacker);
                }
            }
        }

        /// <summary>
        /// 表示中のUnitをWASDで移動し、敵の手動操作では自動経路を終了します。
        /// </summary>
        private void MoveActor(UnitBehavior actor, bool isEnemy)
        {
            if (actor == null || !actor.Status.IsAlive)
            {
                return;
            }
            Vector3 axes = new Vector3((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                0.0f, (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            if (axes.sqrMagnitude == 0.0f)
            {
                return;
            }

            if (isEnemy)
            {
                if (!_manualEnemyMovement && _orbit != null)
                {
                    _orbit.Stop();
                    Vector2Int cell = _stage.FindNearestCell(actor.MicroUnitBehavior.transform.position);
                    actor.MicroUnitBehavior.SetCurrentCoordinate(cell);
                    actor.TacticalMapUnitBehavior.SetCurrentCoordinate(cell);
                    _orbit = null;
                }
                _manualEnemyMovement = true;
                actor.Status.ClearMigrationPath();
            }
            if (actor.Status.IsMovable)
            {
                return;
            }

            Vector3 direction = Quaternion.Euler(0.0f, actor.MicroUnitBehavior.UnitCamera.transform.eulerAngles.y, 0.0f) * axes.normalized;
            Vector2Int current = actor.MicroUnitBehavior.GetCurrentCoordinate();
            Vector3 origin = _board.GetMicroPhaseHexCellPosition(current.x, current.y);
            float best = float.NegativeInfinity;
            Vector2Int destination = current;
            foreach (Vector2Int offset in s_offsets)
            {
                Vector2Int next = current + offset;
                if (_board.GetMicroPhaseHexCell(next.x, next.y) == null)
                {
                    continue;
                }

                float score = Vector3.Dot(direction, (_board.GetMicroPhaseHexCellPosition(next.x, next.y) - origin).normalized);
                if (score > best)
                {
                    best = score;
                    destination = next;
                }
            }

            if (destination != current)
            {
                actor.MicroUnitBehavior.TryLerpMoveToCoordinate(destination.x, destination.y);
            }
        }

        /// <summary>
        /// 通常UIを隠し、撮影視点と壁・ミニマップの表示を維持します。
        /// </summary>
        private void LateUpdate()
        {
            bool enemyView = _camera != null && _camera.IsEnemyView;
            _ui.Refresh(_canvases, _showMap && !_showFullMap, _scope, !enemyView && !_showFullMap && !_showSetup);
            if (!_manualEnemyMovement)
            {
                _orbit?.SyncMap();
            }

            if (_camera != null && _attacker != null)
            {
                _hasFired |= !float.IsNegativeInfinity(_attacker.LastAttackTime);
                _camera.Follow(_attacker, _enemy);
                if ((PranamCaptureSelection.IsObscura(_activeWeapon) || _activeWeapon is EnhancedRadarPranamData) && _enemy != null)
                {
                    _enemy.RefreshStealthPresentation();
                }
                _camera.Camera.enabled = !_showFullMap && !_playerInput.IsPlanning;
                _stage.ShowWall(_camera.IsEnemyView || _hasFired);
            }

            if (_mapCamera != null)
            {
                _mapCamera.gameObject.SetActive(_showFullMap);
                _mapCamera.enabled = _showFullMap;
            }

            Cursor.lockState = !_showSetup && !_showFullMap && !_busy && _attacker != null && Application.isFocused
                ? (_playerInput.IsPlanning ? CursorLockMode.Confined : CursorLockMode.Locked) : CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
        }

        /// <summary>
        /// 撮影中はミニマップだけを描き、準備パネルはF1で表示します。
        /// </summary>
        private void OnGUI()
        {
            if (!_showSetup)
            {
                return;
            }

            PranamCaptureSetupAction action = _selection.Draw(_ready && !_busy, _status);
            if (action == PranamCaptureSetupAction.Apply)
            {
                _ = ResetTrialAsync();
            }
            else if (action == PranamCaptureSetupAction.Close)
            {
                _showSetup = false;
                _playerInput.IsBlocked = _attacker == null;
                Time.timeScale = 1.0f;
            }
        }

        /// <summary>
        /// 初期化待機に上限を設けます。
        /// </summary>
        private static void CheckDeadline(float deadline)
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                throw new TimeoutException("兵装撮影シーンの初期化がタイムアウトしました。");
            }
        }

        /// <summary>
        /// エラーを撮影画面へ混ぜず、準備パネルへ表示します。
        /// </summary>
        private void Fail(Exception exception)
        {
            _status = exception.Message;
            _showSetup = true;
            _playerInput.IsBlocked = true;
            Debug.LogException(exception, this);
        }

        /// <summary>
        /// 試行の演出、罠、ユニットと生成済みPranaをまとめて破棄します。
        /// </summary>
        private void RemoveTrial()
        {
            _camera?.Dispose();
            _camera = null;
            _orbit = null;
            _scope = null;
            _manualEnemyMovement = false;
            _showFullMap = false;
            _playerInput.IsPlanning = false;
            if (MatchPhaseManager.Instance != null)
            {
                MatchPhaseManager.Instance.MacroPlanning = null;
            }
            _stage?.Dispose();
            if (_board != null)
            {
                _board.Traps?.ClearTraps();
                _board.Decoys?.ClearDecoys();
                _board.Radars?.ClearRadars();
                _board.Acceleration?.ClearAcceleration();
            }
            _started = false;
            _trapFinalApproachStarted = false;
            _trapFinalSpeed = 0.0f;
            _hasFired = false;
            _playerInput.IsDefending = false;
            _enemyInput.IsUsingWeapon = false;
            _enemyInput.IsViewControlled = false;
            for (int id = 0; id < 2; id++)
            {
                if (UnitManager.Instance != null && UnitManager.Instance.TryGetUnit(id, out UnitBehavior unit))
                {
                    UnitManager.Instance.UnregisterUnit(id);
                    Destroy(unit.gameObject);
                }
            }

            if (_initialRoots != null && gameObject.scene.IsValid() && gameObject.scene.isLoaded)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    if (!_initialRoots.Contains(root))
                    {
                        Destroy(root);
                    }
                }
            }

            _attacker = null;
            _enemy = null;
        }

        /// <summary>
        /// 常駐サービスと専用描画先を解放し、Editorの状態を復元します。
        /// </summary>
        private void OnDestroy()
        {
            if (!_ownsRuntime)
            {
                return;
            }

            RemoveTrial();
            _selection.Dispose();
            _ui.Dispose();

            foreach (GameObject service in _services)
            {
                if (service != null)
                {
                    Destroy(service);
                }
            }

            Time.timeScale = _previousTimeScale;
            AudioListener.pause = _previousAudioPause;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 防御実演の相手兵装の使用入力と、敵視点の目線操作を渡します。
        /// </summary>
        private sealed class EnemyInput : IUnitInput
        {
            public bool IsUsingWeapon { get; set; }
            public bool IsViewControlled { get; set; }

            public UnitInputState CurrentState
            {
                get
                {
                    UnitInputState state = UnitInputState.CreateDefault();
                    state.IsPrimaryHeld = IsUsingWeapon;
                    state.IsPrimaryPressed = IsUsingWeapon;
                    if (IsViewControlled)
                    {
                        state.PrimaryAxis = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
                    }
                    return state;
                }
            }
        }
    }
}
#endif
