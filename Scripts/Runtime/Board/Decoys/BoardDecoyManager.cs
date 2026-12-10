using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Board.Networking;
using PranaTactics.Core;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.Networking;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Board
{
    /// <summary>
    /// デコイの生成裁定、ランダム移動、期限とチーム別の見破りを統括します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoardManager))]
    public sealed class BoardDecoyManager : MonoBehaviour
    {
        /// <summary>
        /// デコイの状態、描画と二重適用を防ぐレジストリです。
        /// </summary>
        private readonly Dictionary<string, BoardDecoyState> _states = new();
        private readonly Dictionary<string, BoardDecoyView> _views = new();
        private readonly HashSet<string> _requests = new();
        private readonly HashSet<string> _removed = new();
        private readonly List<string> _buffer = new();
        private readonly BoardDecoyRegistry _registry = new();
        private BoardManager _board;
        private BoardDecoyNetwork _network;
        private bool _wasMicro;
        private int _microTurn;
        private float _nextSnapshot;
        private float _nextDiscovery;

        private int CurrentTurn => MatchManager.Instance != null ? MatchManager.Instance.CurrentTurn : 0;

        /// <summary>
        /// ボードに接続し、既存の通信方式に対応するアダプターを用意します。
        /// </summary>
        private void Awake()
        {
            _board = GetComponent<BoardManager>();
            _network = GetComponent<BoardDecoyNetwork>();
            if (_network == null)
            {
                _network = gameObject.AddComponent<BoardDecoyNetwork>();
            }
        }

        /// <summary>
        /// 共有生成上限を現在のターンに対して確認します。
        /// </summary>
        public bool CanDeploy(int owner, int maximum)
        {
            return _registry.CanDeploy(owner, CurrentTurn, maximum);
        }

        /// <summary>
        /// 生成場所やコストをクライアントへ委ねず、所有兵装だけを指定して要求します。
        /// </summary>
        internal bool RequestDeployment(Decoy weapon, int owner)
        {
            return _network.Request(new BoardDecoyMessage
            {
                Command = BoardDecoyCommand.Request,
                Id = Guid.NewGuid().ToString("N"),
                OwnerId = owner,
                IsMain = weapon.IsMain,
                Slot = weapon.Number
            });
        }

        /// <summary>
        /// ホスト上のUnitと兵装データから、現在地への生成を一度だけ確定します。
        /// </summary>
        internal void HandleRequest(BoardDecoyMessage request, int sender)
        {
            if (!_network.HasAuthority || request == null || string.IsNullOrWhiteSpace(request.Id) || _requests.Contains(request.Id))
            {
                return;
            }
            UnitManager units = UnitManager.Instance;
            if (units == null || !units.TryGetUnit(request.OwnerId, out UnitBehavior unit) || !_network.CanControl(unit, sender))
            {
                return;
            }
            _requests.Add(request.Id);
            Decoy weapon = FindWeapon(request);
            if (weapon == null || !weapon.CanDeploy())
            {
                request.Command = BoardDecoyCommand.Rejected;
                _network.Broadcast(request);
                return;
            }
            Vector2Int coordinate = unit.MicroUnitBehavior.GetCurrentCoordinate();
            if (!_board.TryGetMicroPhaseSurfacePosition(coordinate, out Vector3 surface))
            {
                request.Command = BoardDecoyCommand.Rejected;
                _network.Broadcast(request);
                return;
            }
            DecoyPranamData data = weapon.Data;
            request.Command = BoardDecoyCommand.Created;
            request.TeamId = unit.TeamId;
            request.CharacterName = unit.Status.UnitName;
            request.CreatedTurn = CurrentTurn;
            request.ExpiresTurn = BoardDecoyRegistry.CalculateExpiryTurn(CurrentTurn, data.LifetimeMicroPhases);
            request.X = coordinate.x;
            request.Y = coordinate.y;
            request.TargetX = coordinate.x;
            request.TargetY = coordinate.y;
            Bounds body = GetBodyBounds(unit);
            request.BodySize = body.size;
            request.BodyCenterOffset = body.center - unit.MicroUnitBehavior.transform.position;
            float footOffset = Mathf.Max(0.0f, request.BodySize.y * 0.5f - request.BodyCenterOffset.y);
            request.From = surface + Vector3.up * footOffset;
            request.To = request.From;
            request.MoveSpeed = Mathf.Max(0.0f, unit.Status.MoveSpeed);
            request.WalkSpeed = Mathf.Max(0.0f, unit.Status.WalkMoveSpeed);
            request.MinimumStop = data.MinimumStopSeconds;
            request.MaximumStop = data.MaximumStopSeconds;
            request.MaximumClimb = unit.MaximumClimbStep;
            _network.Broadcast(request);
        }

        /// <summary>
        /// 通常の兵装階層から要求元を解決します。
        /// </summary>
        private static Decoy FindWeapon(BoardDecoyMessage message)
        {
            if (UnitManager.Instance == null || !UnitManager.Instance.TryGetUnit(message.OwnerId, out UnitBehavior unit))
            {
                return null;
            }
            Transform root = message.IsMain ? unit.TacticalMapUnitBehavior.GetMainPranamTransform() : unit.TacticalMapUnitBehavior.GetSubPranamTransform();
            return root != null && message.Slot >= 0 && message.Slot < root.childCount
                ? root.GetChild(message.Slot).GetComponent<Decoy>() : null;
        }

        /// <summary>
        /// 生成元の身体のColliderを優先し、仮想視認と本物の身体の重なりを判定します。
        /// </summary>
        private static Bounds GetBodyBounds(UnitBehavior unit)
        {
            Collider body = unit.MicroUnitBehavior.Model.GetComponent<Collider>();
            if (body != null && body.enabled && body.gameObject.activeInHierarchy)
            {
                return body.bounds;
            }
            Renderer[] renderers = unit.MicroUnitBehavior.Model.GetComponentsInChildren<Renderer>(true);
            Bounds bounds = new Bounds(unit.MicroUnitBehavior.transform.position + Vector3.up, new Vector3(0.5f, 2.0f, 0.5f));
            bool hasBody = false;
            foreach (Renderer renderer in renderers)
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                {
                    if (hasBody)
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                    else
                    {
                        bounds = renderer.bounds;
                        hasBody = true;
                    }
                }
            }
            return bounds;
        }

        /// <summary>
        /// ホスト確定結果を再送信せず適用し、コストを二重消費しません。
        /// </summary>
        internal void ApplyMessage(BoardDecoyMessage message)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.Id))
            {
                return;
            }
            switch (message.Command)
            {
                case BoardDecoyCommand.Created:
                    if (_removed.Contains(message.Id) || !_registry.RecordCreation(message.Id, message.OwnerId, message.CreatedTurn))
                    {
                        return;
                    }
                    _states.Add(message.Id, new BoardDecoyState(message));
                    CreateView(message);
                    FindWeapon(message)?.ApplyDeployment(true);
                    break;
                case BoardDecoyCommand.Rejected:
                    FindWeapon(message)?.ApplyDeployment(false);
                    break;
                case BoardDecoyCommand.Motion:
                    if (_states.TryGetValue(message.Id, out BoardDecoyState moving))
                    {
                        moving.ApplyMotion(message);
                    }
                    break;
                case BoardDecoyCommand.Discovered:
                    _registry.Discover(message.Id, message.ObserverTeamId);
                    break;
                case BoardDecoyCommand.Removed:
                    _removed.Add(message.Id);
                    _states.Remove(message.Id);
                    if (_views.TryGetValue(message.Id, out BoardDecoyView view))
                    {
                        view.Dispose();
                        _views.Remove(message.Id);
                    }
                    break;
            }
        }

        /// <summary>
        /// 生成元の撃破通知が先に届いた場合も、登録済みキャラクターのマップモデルを使用します。
        /// </summary>
        private void CreateView(BoardDecoyMessage message)
        {
            GameObject map = null;
            GameObject macro = null;
            if (UnitManager.Instance != null && UnitManager.Instance.TryGetUnit(message.OwnerId, out UnitBehavior owner))
            {
                map = owner.TacticalMapUnitBehavior.Model;
                macro = owner.MacroUnitBehavior.Model;
            }
            else
            {
                GameObject prefab = GameDataRepository.Instance?.GetCharacterData(message.CharacterName)?.UnitPrefab;
                if (prefab != null)
                {
                    map = prefab.GetComponentInChildren<TacticalMapUnitBehavior>(true)?.Model;
                    macro = prefab.GetComponentInChildren<MacroUnitBehavior>(true)?.Model;
                }
            }
            if (map != null && macro != null)
            {
                _views.Add(message.Id, new BoardDecoyView(map, macro, message.TeamId, transform));
            }
        }

        /// <summary>
        /// ミクロ中のみ移動し、終了回数に従ってホストが期限切れを確定します。
        /// </summary>
        private void Update()
        {
            bool micro = MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
            if (_wasMicro && !micro)
            {
                if (_network.HasAuthority)
                {
                    Expire(_microTurn);
                }
                CenterDecoys();
            }
            _wasMicro = micro;
            if (!micro)
            {
                return;
            }
            _microTurn = CurrentTurn;
            foreach (BoardDecoyState state in _states.Values)
            {
                state.Data.Elapsed += Time.deltaTime;
                if (_network.HasAuthority && state.Progress >= 1.0f)
                {
                    ChooseMotion(state);
                }
            }
            if (_network.HasAuthority && Time.time >= _nextSnapshot)
            {
                _nextSnapshot = Time.time + 0.25f;
                foreach (BoardDecoyState state in _states.Values)
                {
                    state.Data.Revision++;
                    _network.Broadcast(state.Data.Copy(BoardDecoyCommand.Motion));
                }
            }
            if (Time.time >= _nextDiscovery)
            {
                _nextDiscovery = Time.time + 0.15f;
                DiscoverVisibleFakes();
            }
        }

        /// <summary>
        /// フェイズ終了時に最後の確定マスへ戻し、ホストの最終位置を全端末へ同期します。
        /// </summary>
        private void CenterDecoys()
        {
            foreach (BoardDecoyState state in _states.Values)
            {
                Vector2Int coordinate = state.Coordinate;
                if (!TryGetCenteredPosition(state.Data, coordinate, out Vector3 position))
                {
                    continue;
                }

                state.SnapToCell(coordinate, position);
                if (_network.HasAuthority)
                {
                    state.Data.Revision++;
                    _network.Broadcast(state.Data.Copy(BoardDecoyCommand.Motion));
                }
            }
        }

        /// <summary>
        /// 接地高と身体の足元オフセットを使って、マス中央のミクロ位置を取得します。
        /// </summary>
        private bool TryGetCenteredPosition(BoardDecoyMessage data, Vector2Int coordinate, out Vector3 position)
        {
            if (!_board.TryGetMicroPhaseSurfacePosition(coordinate, out position))
            {
                return false;
            }
            float footOffset = Mathf.Max(0.0f, data.BodySize.y * 0.5f - data.BodyCenterOffset.y);
            position.y += footOffset;
            return true;
        }

        /// <summary>
        /// ホストだけが停止・歩行・通常移動と通行可能な隣接マスを選びます。
        /// </summary>
        private void ChooseMotion(BoardDecoyState state)
        {
            BoardDecoyMessage data = state.Data;
            Vector2Int current = state.Coordinate;
            if (!TryGetCenteredPosition(data, current, out Vector3 position))
            {
                return;
            }
            data.X = current.x;
            data.Y = current.y;
            data.TargetX = current.x;
            data.TargetY = current.y;
            data.From = position;
            data.To = position;
            data.Elapsed = 0.0f;
            data.Duration = UnityEngine.Random.Range(data.MinimumStop, data.MaximumStop);
            int mode = UnityEngine.Random.Range(0, 3);
            float speed = mode == 1 ? data.WalkSpeed : data.MoveSpeed;
            if (mode == 0 || speed <= 0.0f)
            {
                return;
            }
            List<Vector2Int> neighbors = _board.GetAdjacentHexCellCoordinates(current.x, current.y);
            neighbors.RemoveAll(next => !CanStep(current, next, data.MaximumClimb));
            if (neighbors.Count == 0)
            {
                return;
            }
            Vector2Int target = neighbors[UnityEngine.Random.Range(0, neighbors.Count)];
            if (!TryGetCenteredPosition(data, target, out Vector3 targetPosition))
            {
                return;
            }
            data.TargetX = target.x;
            data.TargetY = target.y;
            data.To = targetPosition;
            data.Duration = Mathf.Max(0.1f, Vector3.Distance(position, data.To) / speed);
        }

        /// <summary>
        /// 通常Unitと同じ段差制限を用いて盤外や登れないマスを除外します。
        /// </summary>
        private bool CanStep(Vector2Int from, Vector2Int to, int maximumClimb)
        {
            HexCell first = _board.GetMicroPhaseHexCell(from.x, from.y);
            HexCell next = _board.GetMicroPhaseHexCell(to.x, to.y);
            return first != null && next != null && next.GetFloor() - first.GetFloor() <= maximumClimb;
        }

        /// <summary>
        /// ローカル所有者またはホストのAIの実際の視界で見破りを要求します。
        /// </summary>
        private void DiscoverVisibleFakes()
        {
            UnitManager units = UnitManager.Instance;
            if (units == null)
            {
                return;
            }
            foreach (BoardDecoyState state in _states.Values)
            {
                foreach (UnitBehavior observer in units.GetAllUnitBehaviors())
                {
                    if (observer == null || observer.MicroUnitBehavior == null || observer.MicroUnitBehavior.UnitCamera == null)
                    {
                        continue;
                    }
                    IOnlineService online = NetworkServiceLocator.Online;
                    bool canObserve = online == null || !online.IsInRoom || observer.PlayerId == units.ControlledUnitId ||
                        (_network.HasAuthority && units.IsAIControlledUnit(observer.PlayerId));
                    int team = observer.TeamId;
                    if (!canObserve || !observer.Status.IsAlive || team == state.Data.TeamId || !_registry.IsVisible(state.Data.Id, team))
                    {
                        continue;
                    }
                    if (!CanDisproveDecoy(observer, state))
                    {
                        continue;
                    }
                    var discovery = new BoardDecoyMessage
                    {
                        Command = BoardDecoyCommand.RequestDiscovery,
                        Id = state.Data.Id,
                        ObserverId = observer.PlayerId
                    };
                    _network.Request(discovery);
                }
            }
        }

        /// <summary>
        /// 観測者の所有権とチームを検証し、見破ったチームだけの非表示を確定します。
        /// </summary>
        internal void HandleDiscovery(BoardDecoyMessage message, int sender)
        {
            UnitManager units = UnitManager.Instance;
            if (!_network.HasAuthority || message == null || units == null ||
                !_states.TryGetValue(message.Id, out BoardDecoyState state) ||
                !units.TryGetUnit(message.ObserverId, out UnitBehavior observer) ||
                !_network.CanControl(observer, sender) || !observer.Status.IsAlive ||
                observer.TeamId < 0 || observer.TeamId == state.Data.TeamId ||
                !_registry.IsVisible(state.Data.Id, observer.TeamId) || !CanDisproveDecoy(observer, state))
            {
                return;
            }
            var result = state.Data.Copy(BoardDecoyCommand.Discovered);
            result.ObserverTeamId = observer.TeamId;
            _network.Broadcast(result);
        }

        /// <summary>
        /// 仮想身体の位置を建物に遮られず視認し、本物の敵がいない場合だけ見破ります。
        /// </summary>
        private static bool CanDisproveDecoy(UnitBehavior observer, BoardDecoyState state)
        {
            Camera camera = observer.MicroUnitBehavior != null ? observer.MicroUnitBehavior.UnitCamera : null;
            VisionSensor sensor = camera != null ? camera.GetComponent<VisionSensor>() : null;
            return sensor != null &&
                sensor.CanSeeUnitAt(state.Position, state.Data.BodySize, state.Data.BodyCenterOffset) &&
                !HasRealEnemy(observer, state);
        }

        /// <summary>
        /// 仮想身体の領域に本物の敵Unitの身体が重なっている場合は見破りを保留します。
        /// </summary>
        private static bool HasRealEnemy(UnitBehavior observer, BoardDecoyState state)
        {
            var bounds = new Bounds(state.Position + state.Data.BodyCenterOffset, state.Data.BodySize);
            foreach (UnitBehavior unit in UnitManager.Instance.GetAllUnitBehaviors())
            {
                if (unit.TeamId == observer.TeamId || !unit.Status.IsAlive)
                {
                    continue;
                }
                if (bounds.Intersects(GetBodyBounds(unit)))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 指定ターンのミクロ終了までの寿命を持つデコイを消滅させます。
        /// </summary>
        private void Expire(int turn)
        {
            _buffer.Clear();
            foreach (BoardDecoyState state in _states.Values)
            {
                if (state.Data.ExpiresTurn <= turn)
                {
                    _buffer.Add(state.Data.Id);
                }
            }
            foreach (string id in _buffer)
            {
                _network.Broadcast(_states[id].Data.Copy(BoardDecoyCommand.Removed));
            }
        }

        /// <summary>
        /// 観測チームへ公開しているデコイの位置だけをAIの調査候補へ渡します。
        /// </summary>
        public void AppendSearchCoordinates(int team, ICollection<Vector2Int> coordinates)
        {
            foreach (BoardDecoyState state in _states.Values)
            {
                if (state.Data.TeamId != team && _registry.IsVisible(state.Data.Id, team))
                {
                    coordinates.Add(state.Coordinate);
                }
            }
        }

        /// <summary>
        /// 本物のUnitと同じマップ座標・チームカラーで表示します。
        /// </summary>
        private void LateUpdate()
        {
            if (_states.Count == 0)
            {
                return;
            }

            UnitManager units = UnitManager.Instance;
            int team = units != null && units.IsInitialized ? units.GetTeamId(units.ControlledUnitId) : -1;
            foreach (BoardDecoyState state in _states.Values)
            {
                if (_views.TryGetValue(state.Data.Id, out BoardDecoyView view))
                {
                    view.Refresh(_board, state, team, _registry.IsVisible(state.Data.Id, team));
                }
            }
        }

        /// <summary>
        /// ボード再生成や撮影リセット時にデコイと使用数を破棄します。
        /// </summary>
        public void ClearDecoys()
        {
            foreach (BoardDecoyView view in _views.Values)
            {
                view.Dispose();
            }
            _views.Clear();
            _states.Clear();
            _requests.Clear();
            _removed.Clear();
            _registry.Clear();
            _wasMicro = false;
        }

        /// <summary>
        /// ボード破棄時に専用マテリアルを含む表示を片付けます。
        /// </summary>
        private void OnDestroy()
        {
            ClearDecoys();
        }
    }
}
