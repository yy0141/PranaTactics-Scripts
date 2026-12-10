using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Board.Networking;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Board
{
    /// <summary>
    /// 移動中の一時的な加速、兵装切り替え時の中断と終了後の硬直を管理します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoardManager))]
    public sealed class BoardAccelerationManager : MonoBehaviour
    {
        /// <summary>
        /// 効果、受理済みの要求と終了通知の再利用バッファです。
        /// </summary>
        private readonly AccelerationRegistry _registry = new();
        private readonly HashSet<string> _requests = new();
        private readonly List<BoardAccelerationMessage> _ended = new();
        private BoardAccelerationNetwork _network;

        /// <summary>
        /// 既存の所有権を検証する通信アダプターへ接続します。
        /// </summary>
        private void Awake()
        {
            _network = GetComponent<BoardAccelerationNetwork>();
            if (_network == null)
            {
                _network = gameObject.AddComponent<BoardAccelerationNetwork>();
            }
        }

        /// <summary>
        /// Main/Subを合算し、終了処理待ちも含めて重複発動を防ぎます。
        /// </summary>
        public bool IsActive(int ownerId)
        {
            foreach (AccelerationEffect effect in _registry.Effects)
            {
                if (effect.OwnerId == ownerId)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 発動元の装備スロットだけを指定して裁定を要求します。
        /// </summary>
        internal bool RequestActivation(Accelerate weapon, int ownerId, string id)
        {
            return _network.Request(new BoardAccelerationMessage
            {
                Command = BoardAccelerationCommand.Request,
                Id = id,
                OwnerId = ownerId,
                IsMain = weapon.IsMain,
                Slot = weapon.Number
            });
        }

        /// <summary>
        /// 認証済みの所有者とホスト側の兵装データから、発動を確定します。
        /// </summary>
        internal void HandleRequest(BoardAccelerationMessage request, int sender)
        {
            UnitManager units = UnitManager.Instance;
            if (!_network.HasAuthority || request == null || string.IsNullOrWhiteSpace(request.Id) ||
                _requests.Contains(request.Id) || units == null ||
                !units.TryGetUnit(request.OwnerId, out UnitBehavior owner) || !_network.CanControl(owner, sender))
            {
                return;
            }
            _requests.Add(request.Id);
            Accelerate weapon = FindWeapon(request.OwnerId, request.IsMain, request.Slot);
            if (weapon == null || !weapon.CanActivate())
            {
                request.Command = BoardAccelerationCommand.Rejected;
                _network.Broadcast(request);
                return;
            }
            request.Command = BoardAccelerationCommand.Activated;
            request.Speed = weapon.Data.GroundMoveSpeed;
            request.MaximumJumpSpeedMultiplier = weapon.Data.MaximumJumpSpeedMultiplier;
            request.Duration = weapon.Data.Duration;
            request.Recovery = weapon.Data.RecoveryTime;
            _network.Broadcast(request);
        }

        /// <summary>
        /// 所有者が兵装を切り替えた瞬間に解除し、ホストにも中断を通知します。
        /// </summary>
        internal void CancelActivation(Accelerate weapon, int ownerId)
        {
            AccelerationEffect active = null;
            foreach (AccelerationEffect effect in _registry.Effects)
            {
                if (effect.OwnerId == ownerId && effect.IsMain == weapon.IsMain && effect.Slot == weapon.Number)
                {
                    active = effect;
                    break;
                }
            }
            if (active == null)
            {
                return;
            }
            _network.Request(new BoardAccelerationMessage
            {
                Id = active.Id,
                Command = BoardAccelerationCommand.Cancel,
                OwnerId = ownerId,
                IsMain = active.IsMain,
                Slot = active.Slot
            });
            UnitManager units = UnitManager.Instance;
            bool canRecover = IsMicroPhase() && units != null &&
                units.TryGetUnit(ownerId, out UnitBehavior owner) && owner.Status.IsAlive;
            EndEffect(active.Id, canRecover);
        }

        /// <summary>
        /// 発動元Unitの所有者から届いた中断だけを確定します。
        /// </summary>
        internal void HandleCancellation(BoardAccelerationMessage request, int sender)
        {
            UnitManager units = UnitManager.Instance;
            if (!_network.HasAuthority || request == null || units == null ||
                !units.TryGetUnit(request.OwnerId, out UnitBehavior owner) || !_network.CanControl(owner, sender) ||
                !_registry.TryGet(request.Id, out AccelerationEffect effect) || effect.OwnerId != request.OwnerId ||
                effect.IsMain != request.IsMain || effect.Slot != request.Slot)
            {
                return;
            }
            _network.Broadcast(new BoardAccelerationMessage
            {
                Id = effect.Id,
                Command = BoardAccelerationCommand.Ended,
                ApplyRecovery = IsMicroPhase() && owner.Status.IsAlive
            });
        }

        /// <summary>
        /// 非選択スロットでも発動元の兵装を解決します。
        /// </summary>
        private static Accelerate FindWeapon(int ownerId, bool isMain, int slot)
        {
            if (UnitManager.Instance == null || !UnitManager.Instance.TryGetUnit(ownerId, out UnitBehavior owner))
            {
                return null;
            }
            Transform root = isMain ? owner.TacticalMapUnitBehavior.GetMainPranamTransform()
                : owner.TacticalMapUnitBehavior.GetSubPranamTransform();
            return root != null && slot >= 0 && slot < root.childCount
                ? root.GetChild(slot).GetComponent<Accelerate>() : null;
        }

        /// <summary>
        /// ホスト確定結果を再送信せず適用し、コストと終了後の硬直を二重適用しません。
        /// </summary>
        internal void ApplyMessage(BoardAccelerationMessage message)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.Id))
            {
                return;
            }
            switch (message.Command)
            {
                case BoardAccelerationCommand.Activated:
                    if (_registry.TryActivate(message))
                    {
                        FindWeapon(message.OwnerId, message.IsMain, message.Slot)?.ApplyActivation(message.Id, true);
                    }
                    break;
                case BoardAccelerationCommand.Rejected:
                    FindWeapon(message.OwnerId, message.IsMain, message.Slot)?.ApplyActivation(message.Id, false);
                    break;
                case BoardAccelerationCommand.Ended:
                    EndEffect(message.Id, message.ApplyRecovery);
                    break;
            }
        }

        /// <summary>
        /// ホストが確定した加速速度とジャンプ倍率を取得します。
        /// </summary>
        public float ResolveMovementSpeed(int ownerId, float normalSpeed, float runningSpeed, float hitMultiplier,
            out float jumpSpeedMultiplier)
        {
            jumpSpeedMultiplier = 1.0f;
            if (!IsMicroPhase() || !_registry.TryGetActive(ownerId, out AccelerationEffect effect))
            {
                return normalSpeed;
            }
            Accelerate weapon = FindWeapon(effect.OwnerId, effect.IsMain, effect.Slot);
            return weapon != null && weapon.IsSelected
                ? effect.ResolveMovementSpeed(normalSpeed, runningSpeed, hitMultiplier, out jumpSpeedMultiplier)
                : normalSpeed;
        }

        /// <summary>
        /// 有効時間と発動元の選択状態を監視し、通常終了と切り替え時に硬直を適用します。
        /// </summary>
        private void Update()
        {
            _ended.Clear();
            UnitManager units = UnitManager.Instance;
            foreach (AccelerationEffect effect in _registry.Effects)
            {
                effect.Advance(Time.deltaTime);
                bool canRecover = IsMicroPhase() && units != null &&
                    units.TryGetUnit(effect.OwnerId, out UnitBehavior owner) && owner.Status.IsAlive;
                Accelerate weapon = FindWeapon(effect.OwnerId, effect.IsMain, effect.Slot);
                if (!effect.IsActive || !canRecover || weapon == null || !weapon.IsSelected)
                {
                    _ended.Add(new BoardAccelerationMessage
                    {
                        Id = effect.Id,
                        Command = BoardAccelerationCommand.Ended,
                        ApplyRecovery = canRecover
                    });
                }
            }
            foreach (BoardAccelerationMessage message in _ended)
            {
                if (_network.HasAuthority)
                {
                    _network.Broadcast(message);
                }
                else
                {
                    EndEffect(message.Id, message.ApplyRecovery);
                }
            }
        }

        /// <summary>
        /// 一回の終了にだけ硬直を適用し、通常の移動速度の値は書き換えません。
        /// </summary>
        private void EndEffect(string id, bool applyRecovery)
        {
            if (!_registry.TryEnd(id, out AccelerationEffect effect) || !applyRecovery)
            {
                return;
            }
            Accelerate weapon = FindWeapon(effect.OwnerId, effect.IsMain, effect.Slot);
            if (weapon != null)
            {
                weapon.ApplyEndRecovery(effect.Recovery);
            }
            else if (UnitManager.Instance != null && UnitManager.Instance.TryGetUnit(effect.OwnerId, out UnitBehavior owner))
            {
                owner.ApplyLockMovement(effect.Recovery);
            }
        }

        /// <summary>
        /// 戦闘時間中か確認します。
        /// </summary>
        private static bool IsMicroPhase()
        {
            return MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
        }

        /// <summary>
        /// 撮影リセットやボード再生成時に、効果と履歴を破棄します。
        /// </summary>
        public void ClearAcceleration()
        {
            _registry.Clear();
            _requests.Clear();
        }

        /// <summary>
        /// シーン終了後に効果を残しません。
        /// </summary>
        private void OnDisable()
        {
            ClearAcceleration();
        }
    }
}
