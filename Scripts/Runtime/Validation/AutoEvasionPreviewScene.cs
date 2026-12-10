#if UNITY_EDITOR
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
using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Rendering;
using PranaTactics.UI;
using PranaTactics.UI.Gameplay;
using PranaTactics.Unit;
using PranaTactics.Unit.Networking.Local;

namespace PranaTactics.Validation
{
    /// <summary>
    /// 対戦用の地形、射撃、移動裁定を使って自動回避を比較する単独検証シーンです。
    /// </summary>
    [DefaultExecutionOrder(-31900)]
    [DisallowMultipleComponent]
    public sealed class AutoEvasionPreviewScene : MonoBehaviour
    {
        /// <summary>
        /// 攻撃側のメインに装備するGunner、Shooter、Sniper、またはAttackerの兵装です。
        /// </summary>
        [SerializeField]
        [Tooltip("攻撃側が装備する兵装。Gunner、Shooter、Sniper、Attackerのデータを指定できます。")]
        private AttackPranamData _shotData;

        /// <summary>
        /// 強力な攻撃を受けた後も繰り返し計測できるようにするための最低HPです。
        /// </summary>
        private const float k_MinimumDefenderHealth = 2000.0f;

        /// <summary>
        /// 照準や散開を待ち、着弾と経路復帰を観測する時間です。
        /// </summary>
        private const float k_TrialDuration = 6.0f;

        [SerializeField] private string _character = "月白 詩乃";
        [SerializeField] private Vector2Int _focus = new(19, 42);

        /// <summary>
        /// 既定の開始距離に適用する射程の割合です。
        /// </summary>
        private const float k_DefaultRangeRatio = 0.75f;

        private float _cellSpacing;
        private float _attackRange;
        private float _roadCellSpacing;
        private float _maximumShotDistance;
        private float _shotDistance;
        private Vector2Int _roadStep;
        private int _lastRoadCell;
        private Vector3 _roadOrigin;
        private Vector3 _roadDirection;
        private Vector3 _attackerStartPosition;
        private readonly List<GameObject> _services = new();
        private readonly IdleInput _input = new();
        private UnitBehavior _defender;
        private UnitBehavior _attacker;
        private PranamBehavior _weapon;
        private Camera _camera;
        private Vector2Int _origin;
        private Vector2Int _enemyCell;
        private Vector2Int _routeEnd;
        private bool _ready;
        private bool _running;
        private bool _sawEvasion;
        private bool _resumedPath;
        private Vector3 _evasionPosition;
        private string _status = "読み込み中...";
        private Font _font;

        /// <summary>
        /// 通常の試合開始を抑止してローカル検証用サービスを準備します。
        /// </summary>
        private void Awake()
        {
            foreach (MatchManager manager in FindObjectsByType<MatchManager>(FindObjectsInactive.Include))
            {
                manager.enabled = false;
            }

            foreach (GameplayUiSceneLoader loader in FindObjectsByType<GameplayUiSceneLoader>(FindObjectsInactive.Include))
            {
                loader.enabled = false;
            }

            if (GameDataRepository.Instance != null || GameFlowManager.Instance != null || SoundManager.Instance != null)
            {
                Fail(new InvalidOperationException("AutoEvasionPreview を単独で開いてください。"));
                return;
            }

            if (UIManager.Instance == null)
            {
                CreateService<UIManager>();
            }

            GameFlowManager flow = CreateService<GameFlowManager>();
            flow.enabled = false;
            flow.SetSoloPlayState(true);
            CreateService<GameDataRepository>();
            CreateService<SoundManager>();
        }

        /// <summary>
        /// 対戦用の盤面と2体のUnitを初期化します。
        /// </summary>
        private async void Start()
        {
            if (!enabled)
            {
                return;
            }

            CancellationToken token = destroyCancellationToken;
            try
            {
                float deadline = Time.realtimeSinceStartup + 60.0f;
                while (!GameDataRepository.Instance.IsLoaded)
                {
                    if (GameDataRepository.Instance.InitializationError != null)
                    {
                        throw GameDataRepository.Instance.InitializationError;
                    }

                    await WaitNextFrame(deadline, token);
                }

                await GameplayUiSceneLoader.EnsureLoadedAsync(token);
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                {
                    canvas.enabled = false;
                }

                BoardManager board = BoardManager.Instance;
                if (board == null || UnitManager.Instance == null || MatchPhaseManager.Instance == null)
                {
                    throw new InvalidOperationException("盤面、Unit、またはフェイズの管理機能がありません。");
                }

                if (_shotData == null || string.IsNullOrEmpty(_shotData.PrefabResourcePath))
                {
                    throw new InvalidOperationException("Shot DataにPrefab設定済みのGunner、Shooter、Sniper、またはAttackerを指定してください。");
                }

                board.Initialize(board.GetComponent<LocalBoardNetwork>() ?? board.gameObject.AddComponent<LocalBoardNetwork>());
                board.CreateBoard();
                Physics.SyncTransforms();
                FindTrialCells(board);

                var service = new LocalPlayerService();
                service.Initialize(0, new List<PlayerInfo>
                {
                    new() { PlayerId = 0, TeamId = 0, CharacterName = _character, Coordinate = _origin },
                    new() { PlayerId = 1, TeamId = 1, CharacterName = _character, Coordinate = _enemyCell }
                }, false);
                UnitManager.Instance.Initialize(service, new LocalUnitFactory(ConfigureAttackerLoadout));
                MatchPhaseManager.Instance.ChangePhase(MatchPhase.Micro);
                _defender = CreateUnit(0, _origin);
                _attacker = CreateUnit(1, _enemyCell);
                while (!_defender.TacticalMapUnitBehavior.IsPranamInitialized ||
                    !_attacker.TacticalMapUnitBehavior.IsPranamInitialized)
                {
                    if (_defender.TacticalMapUnitBehavior.HasPranamInitializationFailed ||
                        _attacker.TacticalMapUnitBehavior.HasPranamInitializationFailed)
                    {
                        throw new InvalidOperationException("検証Unitの兵装を初期化できません。");
                    }

                    await WaitNextFrame(deadline, token);
                }

                PranamBehavior defenderWeapon = _defender.MicroUnitBehavior.GetPranamBehavior(isMain: true);
                _weapon = _attacker.MicroUnitBehavior.GetPranamBehavior(isMain: true);
                if (defenderWeapon == null || _weapon == null)
                {
                    string side = defenderWeapon == null ? "回避側" : "射撃側";
                    throw new InvalidOperationException($"{side}のUnitにメイン兵装の参照が設定されていません。");
                }

                SelectAttackSlot(defenderWeapon);
                _defender.MicroUnitBehavior.ResetToMainPerspective();
                _defender.Status.SetMaxHealth(Mathf.Max(_defender.Status.MaxHealth, k_MinimumDefenderHealth), restoreHealth: true);
                FindDistanceRoad(board);
                if (!TrySetShotDistance(_attackRange * k_DefaultRangeRatio) &&
                    !TrySetShotDistance(_roadCellSpacing))
                {
                    throw new InvalidOperationException("道路上で攻撃側Unitの開始位置を確定できません。");
                }
                CreateDefenderViewCamera();
                SoundManager.Instance.StopBGM();
                _ready = true;
                _status = "試行を選択してください。";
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
        /// 同じ高さで一直線につながる射撃元、回避開始地点、経路の目的地を探します。
        /// </summary>
        private void FindTrialCells(BoardManager board)
        {
            for (int radius = 0; radius <= 20; radius++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    for (int y = -radius; y <= radius; y++)
                    {
                        if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != radius)
                        {
                            continue;
                        }

                        Vector2Int center = _focus + new Vector2Int(x, y);
                        if (!TryGetStreetPosition(board, center, out Vector3 start))
                        {
                            continue;
                        }

                        foreach (Vector2Int neighbor in board.GetAdjacentHexCellCoordinates(center.x, center.y))
                        {
                            Vector2Int end = center + (center - neighbor);
                            if (!TryGetStreetPosition(board, neighbor, out Vector3 shooter) ||
                                !TryGetStreetPosition(board, end, out Vector3 destination) ||
                                Mathf.Abs(shooter.y - start.y) > 0.1f ||
                                Mathf.Abs(destination.y - start.y) > 0.1f)
                            {
                                continue;
                            }

                            Vector3 high = Vector3.up * 2.0f;
                            int mask = LayerMask.GetMask("Wall");
                            if (Physics.Linecast(shooter + high, destination + high, mask, QueryTriggerInteraction.Collide))
                            {
                                continue;
                            }

                            _origin = center;
                            _enemyCell = neighbor;
                            _routeEnd = end;
                            return;
                        }
                    }
                }
            }

            throw new InvalidOperationException("射撃と移動に使える直線上の道路が見つかりません。");
        }

        private static bool TryGetStreetPosition(BoardManager board, Vector2Int cell, out Vector3 position)
        {
            position = default;
            HexCell hex = board.GetMicroPhaseHexCell(cell.x, cell.y);
            return hex != null && hex.GetFloor() == 0 && board.TryGetMicroPhaseSurfacePosition(cell, out position);
        }

        /// <summary>
        /// 射程を確保できる直線道路を注視地点の近くから探します。
        /// </summary>
        private void FindDistanceRoad(BoardManager board)
        {
            _cellSpacing = board.CellsToDistance(1.0f);
            _attackRange = _weapon.GetActiveRuntimePranam()?.GetAttackRangeRadius() ?? 0.0f;
            if (_attackRange <= 0.0f)
            {
                throw new InvalidOperationException("兵装の射程を取得できません。");
            }

            int wallMask = LayerMask.GetMask("Wall");
            int width = board.GetBoardWidth();
            int height = board.GetBoardHeight();
            int maximumRadius = Mathf.Max(width, height);
            for (int radius = 0; radius < maximumRadius; radius++)
            {
                for (int x = Mathf.Max(1, _focus.x - radius); x <= Mathf.Min(width, _focus.x + radius); x++)
                {
                    for (int y = Mathf.Max(1, _focus.y - radius); y <= Mathf.Min(height, _focus.y + radius); y++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - _focus.x), Mathf.Abs(y - _focus.y)) == radius &&
                            TryFindRoadFrom(board, new Vector2Int(x, y), wallMask))
                        {
                            return;
                        }
                    }
                }
            }

            if (_maximumShotDistance <= 0.0f)
            {
                throw new InvalidOperationException("兵装の射程内に、射撃と回避移動に使える道路が見つかりません。");
            }
        }

        /// <summary>
        /// 左右の斜め方向も含め、射線を確保できる最長の道路を記録します。
        /// </summary>
        private bool TryFindRoadFrom(BoardManager board, Vector2Int center, int wallMask)
        {
            if (!TryGetStreetPosition(board, center, out Vector3 origin))
            {
                return false;
            }

            foreach (Vector2Int neighbor in board.GetAdjacentHexCellCoordinates(center.x, center.y))
            {
                Vector2Int step = neighbor - center;
                Vector2Int routeEnd = center - step;
                if (!TryGetAlignedStreetPosition(board, routeEnd, origin, out Vector3 routePosition) ||
                    !IsRoadSightClear(origin, routePosition, wallMask) ||
                    !TryGetAlignedStreetPosition(board, neighbor, origin, out Vector3 firstPosition))
                {
                    continue;
                }

                Vector3 direction = firstPosition - origin;
                direction.y = 0.0f;
                float spacing = direction.magnitude;
                if (spacing <= 0.0f || spacing > _attackRange)
                {
                    continue;
                }

                int cellsInRange = Mathf.CeilToInt(_attackRange / spacing);
                for (int cellIndex = 1; cellIndex <= cellsInRange; cellIndex++)
                {
                    Vector2Int cell = center + step * cellIndex;
                    if (!TryGetAlignedStreetPosition(board, cell, origin, out Vector3 position))
                    {
                        break;
                    }

                    Vector3 end = Vector3.MoveTowards(origin, position, _attackRange);
                    if (!IsRoadSightClear(origin, end, wallMask))
                    {
                        break;
                    }

                    float distance = Mathf.Min(spacing * cellIndex, _attackRange);
                    if (distance > _maximumShotDistance)
                    {
                        _origin = center;
                        _routeEnd = routeEnd;
                        _roadOrigin = origin;
                        _roadDirection = direction / spacing;
                        _roadStep = step;
                        _roadCellSpacing = spacing;
                        _lastRoadCell = cellIndex;
                        _maximumShotDistance = distance;
                    }

                    if (distance >= _attackRange)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 基準地点と同じ高さの道路マスを取得します。
        /// </summary>
        private static bool TryGetAlignedStreetPosition(BoardManager board, Vector2Int cell, Vector3 origin, out Vector3 position)
        {
            return TryGetStreetPosition(board, cell, out position) && Mathf.Abs(position.y - origin.y) <= 0.1f;
        }

        /// <summary>
        /// 道路上の射線がWallに遮られていないか判定します。
        /// </summary>
        private static bool IsRoadSightClear(Vector3 origin, Vector3 destination, int wallMask)
        {
            Vector3 sightHeight = Vector3.up * 2.0f;
            return !Physics.Linecast(origin + sightHeight, destination + sightHeight, wallMask, QueryTriggerInteraction.Collide);
        }

        /// <summary>
        /// 射程内の任意の距離へ、接地を確認して攻撃側Unitを配置します。
        /// </summary>
        private bool TrySetShotDistance(float requestedDistance)
        {
            float distance = Mathf.Clamp(requestedDistance, _roadCellSpacing, _maximumShotDistance);
            Vector3 requestedPosition = _roadOrigin + _roadDirection * distance;
            if (!_attacker.MicroUnitBehavior.TryProjectValidationPosition(requestedPosition, out Vector3 position))
            {
                return false;
            }

            int nearestCell = Mathf.Clamp(Mathf.RoundToInt(distance / _roadCellSpacing), 1, _lastRoadCell);
            _enemyCell = _origin + _roadStep * nearestCell;
            _attackerStartPosition = position;
            _shotDistance = distance;
            ResetTrialPositions(facingEnemy: true);
            _status = "試行を選択してください。";
            return true;
        }

        private UnitBehavior CreateUnit(int playerId, Vector2Int cell)
        {
            UnitBehavior unit = UnitManager.Instance.CreateUnit(new UnitInitializeData
            {
                OwnerId = playerId, TeamId = playerId, LocalTeamId = 0, CharacterName = _character,
                StartX = cell.x, StartY = cell.y
            });
            if (unit == null)
            {
                throw new InvalidOperationException($"検証Unit {playerId} を生成できません。");
            }

            unit.MicroUnitBehavior.SetUnitInput(_input);
            return unit;
        }

        /// <summary>
        /// 攻撃側のメイン先頭へ検証用兵装を装備し、それ以外のスロットは通常装備を使います。
        /// </summary>
        private void ConfigureAttackerLoadout(UnitBehavior unit, UnitInitializeData data)
        {
            if (data.OwnerId != 1)
            {
                return;
            }

            List<List<PranamData>> equipment = GameDataRepository.Instance.GetPranams(data.CharacterName);
            List<PranamData> mainSlots = equipment[0];
            if (mainSlots.Count == 0)
            {
                mainSlots.Add(_shotData);
            }
            else
            {
                mainSlots[0] = _shotData;
            }

            List<PranamData> subSlots = equipment[1];
            if (subSlots.Count == 0)
            {
                subSlots.Add(null);
            }

            if (!unit.TryGetComponent(out UnitPranamLoadout loadout))
            {
                loadout = unit.gameObject.AddComponent<UnitPranamLoadout>();
            }

            loadout.ConfigureSlots(mainSlots, subSlots);
        }

        private void SelectAttackSlot(PranamBehavior weapons)
        {
            List<PranamData> slots = GameDataRepository.Instance.GetPranams(_character)[0];
            for (int slot = 0; slot < slots.Count; slot++)
            {
                if (slots[slot] is AttackPranamData &&
                    (weapons.SelectedSlotIndex == slot || _defender.MicroUnitBehavior.TrySelectPranam(true, slot)))
                {
                    return;
                }
            }

            throw new InvalidOperationException("検証Unitのメインに攻撃兵装がありません。");
        }

        /// <summary>
        /// 移動を終了し、選んだ距離の開始マスへ両Unitを配置して兵装の向きも合わせます。
        /// </summary>
        /// <remarks>
        /// 攻撃者の視認センサーが回避側の身体を検出できるよう、身体のRendererを有効にします。
        /// 一人称カメラに接触する身体の描画は、通常のカメラと同じく描画中だけ隠れます。
        /// </remarks>
        private void ResetTrialPositions(bool facingEnemy)
        {
            MicroUnitBehavior defender = _defender.MicroUnitBehavior;
            MicroUnitBehavior attacker = _attacker.MicroUnitBehavior;
            defender.PrepareForMicroPhase();
            attacker.PrepareForMicroPhase();
            _defender.Status.ClearMigrationPath();
            _defender.ApplyTeleportMoveToCoordinate(_origin.x, _origin.y);
            _defender.ShowBodyForCapture();
            _attacker.ApplyTeleportMoveToCoordinate(_enemyCell.x, _enemyCell.y);
            attacker.transform.position = _attackerStartPosition;
            _attacker.TacticalMapUnitBehavior.ApplyMicroMovementWorldPosition(_enemyCell, _attackerStartPosition);
            defender.GetAttackPrediction()?.ClearThreats();

            Vector3 direction = attacker.transform.position - defender.transform.position;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            defender.AlignPerspectiveAndPranamYaw(facingEnemy ? yaw : yaw + 180.0f);
            attacker.AlignPerspectiveAndPranamYaw(yaw + 180.0f);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// 同じ射線で正面・背後・移動中を比較します。
        /// </summary>
        private async void RunTrial(bool facingEnemy, bool hasRoute)
        {
            _running = true;
            _sawEvasion = false;
            _resumedPath = false;
            try
            {
                CancellationToken token = destroyCancellationToken;
                MicroUnitBehavior micro = _defender.MicroUnitBehavior;
                ResetTrialPositions(facingEnemy);
                _defender.Status.SetHealth(_defender.Status.MaxHealth);
                _attacker.Status.SetHealth(_attacker.Status.MaxHealth);
                await Awaitable.NextFrameAsync(token);

                int previousUseCount = _weapon.UseCount;
                _weapon.UsePranam();
                _weapon.ReleasePranam();
                if (hasRoute)
                {
                    _defender.Status.SetMigrationPath(new[] { _routeEnd });
                    _defender.Status.BeginMigrationExecution();
                }

                _status = "攻撃・回避・HP・経路を計測中...";
                float end = Time.time + k_TrialDuration;
                while (Time.time < end)
                {
                    if (micro.IsAutoEvading)
                    {
                        _sawEvasion = true;
                        _evasionPosition = micro.transform.position;
                    }
                    else if (_sawEvasion && hasRoute &&
                        (micro.transform.position - _evasionPosition).sqrMagnitude > 0.25f)
                    {
                        _resumedPath = true;
                    }

                    await Awaitable.NextFrameAsync(token);
                }

                float damage = _defender.Status.MaxHealth - _defender.Status.CurrentHealth;
                _status = _weapon.UseCount == previousUseCount
                    ? "攻撃が成立しませんでした。射程・射線・照準を確認してください。"
                    : $"回避 {(_sawEvasion ? "あり" : "なし")}  /  被ダメージ {damage:0.#}" +
                    (hasRoute ? $"  /  経路復帰 {(_resumedPath ? "あり" : "なし")}" +
                    $"  /  到着 {(micro.GetCurrentCoordinate() == _routeEnd ? "済" : "未")}" : string.Empty);
                float distanceInCells = _shotDistance / _cellSpacing;
                Debug.Log($"[AutoEvasionPreview] 距離={distanceInCells:0.##}マス, 正面={facingEnemy}, 経路あり={hasRoute}, {_status}", this);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
            finally
            {
                ClearAttackerPrana();
                _running = false;
            }
        }

        /// <summary>
        /// 試行が終わった時点で残っている攻撃側の弾とエフェクトを破棄します。
        /// </summary>
        private void ClearAttackerPrana()
        {
            if (_attacker == null || _weapon == null)
            {
                return;
            }

            foreach (PranaBase prana in _attacker.GetComponentsInChildren<PranaBase>(true))
            {
                if (prana.OwnerPlayerId == _attacker.PlayerId && prana.IsMain)
                {
                    _weapon.ApplyDestroyPrana(prana.PranaId);
                }
            }
        }

        /// <summary>
        /// 回避側のゲーム内カメラと同じ設定で、検証画面を描画するカメラを用意します。
        /// </summary>
        /// <remarks>
        /// 回避側Unitの子に配置し、ゲーム内カメラと同じ近クリップ面の接触処理を適用します。
        /// </remarks>
        private void CreateDefenderViewCamera()
        {
            MicroUnitBehavior defender = _defender.MicroUnitBehavior;
            Camera defenderCamera = defender.UnitCamera;
            if (defenderCamera == null)
            {
                throw new InvalidOperationException("回避側Unitの視点カメラが設定されていません。");
            }

            GameObject observer = new("Auto Evasion Defender View");
            observer.transform.SetParent(defender.transform, worldPositionStays: false);
            _camera = observer.AddComponent<Camera>();
            _camera.CopyFrom(defenderCamera);
            _camera.targetTexture = null;
            GameplayCameraBackground.Configure(_camera, isMacroView: false);
            _camera.enabled = true;
        }

        /// <summary>
        /// 回避側の目の位置から攻撃者の身体中央を追い続けます。
        /// </summary>
        /// <remarks>
        /// 正面と背後の試行で使う照準や視認判定の向きは、描画カメラから変更しません。
        /// </remarks>
        private void LateUpdate()
        {
            if (!_ready || _defender == null || _attacker == null)
            {
                return;
            }

            MicroUnitBehavior defender = _defender.MicroUnitBehavior;
            MicroUnitBehavior attacker = _attacker.MicroUnitBehavior;
            defender.SwitchCamera(false);
            attacker.SwitchCamera(false);

            Vector3 position = defender.UnitCamera.transform.position;
            Vector3 target = attacker.TryGetShieldBody(out Vector3 center, out _, out _)
                ? center
                : attacker.transform.position;
            Vector3 direction = target - position;
            _camera.transform.position = position;
            if (direction.sqrMagnitude > 0.0001f)
            {
                _camera.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnGUI()
        {
            _font ??= Font.CreateDynamicFontFromOSFont("Yu Gothic UI", 16);
            if (_font != null)
            {
                GUI.skin.font = _font;
            }

            GUILayout.BeginArea(new Rect(16, 16, 530, 220), GUI.skin.box);
            GUILayout.Label("ミクロフェイズ 自動回避の検証");
            if (_ready)
            {
                GUILayout.Label($"{_shotData.DisplayName}  /  回避側の走行速度 {_defender.Status.MoveSpeed:0.##}");
                DrawDistanceSelector();
            }
            GUI.enabled = _ready && !_running;
            if (GUILayout.Button("正面から攻撃（停止中）"))
            {
                RunTrial(true, false);
            }
            if (GUILayout.Button("背後から攻撃（停止中）"))
            {
                RunTrial(false, false);
            }
            if (GUILayout.Button("正面から攻撃（経路移動と復帰）"))
            {
                RunTrial(true, true);
            }
            GUI.enabled = true;
            GUILayout.Label(_status);
            GUILayout.EndArea();
        }

        /// <summary>
        /// 距離に対応する配置を選ぶスライダーを表示します。
        /// </summary>
        private void DrawDistanceSelector()
        {
            float distance = _shotDistance / _cellSpacing;
            GUILayout.Label($"Unit間の距離 {distance:0.##}マス  /  兵装の射程 {_attackRange / _cellSpacing:0.##}マス");
            bool canAdjust = !_running && _maximumShotDistance > _roadCellSpacing;
            GUI.enabled = canAdjust;
            float requestedDistance = GUILayout.HorizontalSlider(_shotDistance, _roadCellSpacing, _maximumShotDistance);
            if (canAdjust && !Mathf.Approximately(requestedDistance, _shotDistance) && !TrySetShotDistance(requestedDistance))
            {
                _status = "指定した距離に立てる場所がありません。";
            }
            GUI.enabled = true;
        }

        private T CreateService<T>() where T : Component
        {
            var service = new GameObject("Auto Evasion Preview " + typeof(T).Name);
            _services.Add(service);
            return service.AddComponent<T>();
        }

        private static async Awaitable WaitNextFrame(float deadline, CancellationToken token)
        {
            if (Time.realtimeSinceStartup >= deadline)
            {
                throw new TimeoutException("検証シーンの初期化がタイムアウトしました。");
            }

            await Awaitable.NextFrameAsync(token);
        }

        private void Fail(Exception exception)
        {
            _status = exception.Message;
            Debug.LogException(exception, this);
        }

        private void OnDestroy()
        {
            foreach (GameObject service in _services)
            {
                Destroy(service);
            }

            if (_font != null)
            {
                Destroy(_font);
            }
        }

        private sealed class IdleInput : IUnitInput
        {
            public UnitInputState CurrentState => UnitInputState.CreateDefault();
        }
    }
}
#endif
