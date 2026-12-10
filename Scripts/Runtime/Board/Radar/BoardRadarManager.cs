using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Board.Networking;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Board
{
    /// <summary>
    /// レーダーの発動裁定、装備から独立した継続索敵と味方のマップ表示を管理します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoardManager))]
    public sealed class BoardRadarManager : MonoBehaviour
    {
        /// <summary>
        /// 索敵の寿命、表示と受理済み要求を保持します。
        /// </summary>
        private readonly RadarScanRegistry _registry = new();
        private readonly Dictionary<string, RadarMapView> _views = new();
        private readonly HashSet<string> _requests = new();
        private readonly List<string> _ended = new();
        private BoardManager _board;
        private BoardRadarNetwork _network;

        /// <summary>
        /// ボードと所有権を検証する通信アダプターへ接続します。
        /// </summary>
        private void Awake()
        {
            _board = GetComponent<BoardManager>();
            _network = GetComponent<BoardRadarNetwork>();
            if (_network == null)
            {
                _network = gameObject.AddComponent<BoardRadarNetwork>();
            }
        }

        /// <summary>
        /// Main/Subを合算して同一Unitの継続索敵を確認します。
        /// </summary>
        public bool IsActive(int ownerId)
        {
            return _registry.IsActive(ownerId);
        }

        /// <summary>
        /// 発動元スロットだけを指定し、コストや索敵条件をホストへ委ねます。
        /// </summary>
        internal bool RequestActivation(EnhancedRadar weapon, int ownerId, string id)
        {
            return _network.Request(new BoardRadarMessage
            {
                Command = BoardRadarCommand.Request,
                Id = id,
                OwnerId = ownerId,
                IsMain = weapon.IsMain,
                Slot = weapon.Number
            });
        }

        /// <summary>
        /// 送信者の所有権とホスト側の兵装状態を検証して発動を確定します。
        /// </summary>
        internal void HandleRequest(BoardRadarMessage request, int sender)
        {
            UnitManager units = UnitManager.Instance;
            if (!_network.HasAuthority || request == null || string.IsNullOrWhiteSpace(request.Id) ||
                _requests.Contains(request.Id) || units == null ||
                !units.TryGetUnit(request.OwnerId, out UnitBehavior owner) || !_network.CanControl(owner, sender))
            {
                return;
            }
            _requests.Add(request.Id);
            EnhancedRadar weapon = FindWeapon(request);
            if (weapon == null || !weapon.CanActivate())
            {
                request.Command = BoardRadarCommand.Rejected;
                _network.Broadcast(request);
                return;
            }
            request.Command = BoardRadarCommand.Activated;
            request.TeamId = owner.TeamId;
            request.Radius = weapon.Data.Radius;
            request.Duration = weapon.Data.Duration;
            _network.Broadcast(request);
        }

        /// <summary>
        /// 装備が非選択になっていても元のスロットを解決します。
        /// </summary>
        private static EnhancedRadar FindWeapon(BoardRadarMessage message)
        {
            if (UnitManager.Instance == null || !UnitManager.Instance.TryGetUnit(message.OwnerId, out UnitBehavior owner))
            {
                return null;
            }
            Transform root = message.IsMain ? owner.TacticalMapUnitBehavior.GetMainPranamTransform()
                : owner.TacticalMapUnitBehavior.GetSubPranamTransform();
            return root != null && message.Slot >= 0 && message.Slot < root.childCount
                ? root.GetChild(message.Slot).GetComponent<EnhancedRadar>() : null;
        }

        /// <summary>
        /// 確定結果を再送信せず適用し、発動とコストを二重適用しません。
        /// </summary>
        internal void ApplyMessage(BoardRadarMessage message)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.Id))
            {
                return;
            }
            switch (message.Command)
            {
                case BoardRadarCommand.Activated:
                    if (!_registry.TryActivate(message.Id, message.OwnerId, message.TeamId, message.Radius, message.Duration))
                    {
                        return;
                    }
                    _views.Add(message.Id, new RadarMapView(transform));
                    FindWeapon(message)?.ApplyActivation(message.Id, true);
                    RefreshPresentations();
                    break;
                case BoardRadarCommand.Rejected:
                    FindWeapon(message)?.ApplyActivation(message.Id, false);
                    break;
                case BoardRadarCommand.Ended:
                    EndScan(message.Id);
                    break;
            }
        }

        /// <summary>
        /// 各チームの生存Unitを中心とする水平円に、対象の敵が入っているか確認します。
        /// </summary>
        /// <remarks>
        /// 視認集合やステルスの発動状態は変更せず、マップ公開だけに使用します。
        /// </remarks>
        public bool IsRevealedToTeam(int teamId, UnitBehavior target)
        {
            if (teamId < 0 || target == null || !target.Status.IsAlive || target.TeamId < 0 ||
                target.TeamId == teamId || target.MicroUnitBehavior == null || !IsMicroPhase())
            {
                return false;
            }
            UnitManager units = UnitManager.Instance;
            if (units == null)
            {
                return false;
            }
            foreach (RadarScan scan in _registry.Scans)
            {
                if (!scan.IsActive || scan.TeamId != teamId ||
                    !units.TryGetUnit(scan.OwnerId, out UnitBehavior owner) || !owner.Status.IsAlive ||
                    owner.TeamId != scan.TeamId || owner.MicroUnitBehavior == null)
                {
                    continue;
                }
                Vector3 delta = target.MicroUnitBehavior.transform.position - owner.MicroUnitBehavior.transform.position;
                if (scan.CanRevealTo(teamId, target.TeamId, delta.x, delta.z))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 有効時間、ミクロ終了と所有Unitの撃破に応じて索敵を終了します。
        /// </summary>
        private void Update()
        {
            _ended.Clear();
            UnitManager units = UnitManager.Instance;
            foreach (RadarScan scan in _registry.Scans)
            {
                scan.Advance(Time.deltaTime);
                if (!scan.IsActive || !IsMicroPhase() || units == null ||
                    !units.TryGetUnit(scan.OwnerId, out UnitBehavior owner) || !owner.Status.IsAlive || owner.TeamId != scan.TeamId)
                {
                    _ended.Add(scan.Id);
                }
            }
            foreach (string id in _ended)
            {
                if (_network.HasAuthority)
                {
                    _network.Broadcast(new BoardRadarMessage { Id = id, Command = BoardRadarCommand.Ended });
                }
                else
                {
                    EndScan(id);
                }
            }
        }

        /// <summary>
        /// 現在の観測チームのマップ表示と使用者に追従する走査線を更新します。
        /// </summary>
        private void LateUpdate()
        {
            if (_registry.Scans.Count == 0)
            {
                return;
            }
            UnitManager units = UnitManager.Instance;
            int teamId = units != null && units.IsInitialized ? units.GetTeamId(units.ControlledUnitId) : -1;
            foreach (RadarScan scan in _registry.Scans)
            {
                if (_views.TryGetValue(scan.Id, out RadarMapView view) && units != null &&
                    units.TryGetUnit(scan.OwnerId, out UnitBehavior owner))
                {
                    view.Refresh(_board, scan, owner, teamId == scan.TeamId && scan.IsActive && IsMicroPhase());
                }
            }
            RefreshPresentations();
        }

        /// <summary>
        /// 一つの索敵だけを解除し、他のレーダーや通常の視認を維持します。
        /// </summary>
        private void EndScan(string id)
        {
            _registry.End(id);
            if (_views.TryGetValue(id, out RadarMapView view))
            {
                view.Dispose();
                _views.Remove(id);
            }
            RefreshPresentations();
        }

        /// <summary>
        /// 通常の戦闘時間中か確認します。
        /// </summary>
        private static bool IsMicroPhase()
        {
            return MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
        }

        /// <summary>
        /// マップ公開の変化を全Unitのローカル表示へ反映します。
        /// </summary>
        private static void RefreshPresentations()
        {
            UnitManager units = UnitManager.Instance;
            if (units == null || !units.IsInitialized)
            {
                return;
            }
            foreach (UnitBehavior unit in units.GetAllUnitBehaviors())
            {
                unit.RefreshStealthPresentation();
            }
        }

        /// <summary>
        /// ボード再生成や撮影リセット時に継続効果と表示を破棄します。
        /// </summary>
        public void ClearRadars()
        {
            _registry.Clear();
            _requests.Clear();
            foreach (RadarMapView view in _views.Values)
            {
                view.Dispose();
            }
            _views.Clear();
            RefreshPresentations();
        }

        /// <summary>
        /// シーンの無効化時にも索敵とマテリアルを残しません。
        /// </summary>
        private void OnDisable()
        {
            ClearRadars();
        }
    }
}
