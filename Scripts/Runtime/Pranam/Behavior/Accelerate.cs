using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 通常入力から加速を要求し、発動時のコストと終了時の硬直を適用します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Accelerate : PranamBase
    {
        /// <summary>
        /// 発動データとホストの裁定を待つ要求です。
        /// </summary>
        private AcceleratePranamData _data;
        private string _pendingId;

        public AcceleratePranamData Data => _data;
        public override bool CanUseHold => false;
        public bool IsSelected => _isInitialized && isActiveAndEnabled &&
            _pranamBehavior != null && _pranamBehavior.SelectedSlotIndex == Number;

        /// <summary>
        /// 兵装スロットへ接続し、攻撃用の範囲検出を無効化します。
        /// </summary>
        public override void Initialize(int playerId, bool isMain, int number, UnitBehavior unitBehavior,
            PranamBehavior pranamBehavior, PranamData pranamData, int startAngle)
        {
            _isInitialized = false;
            if (unitBehavior == null || pranamBehavior == null || pranamData is not AcceleratePranamData data)
            {
                Debug.LogError("アクセラレートの初期化に必要なUnitと兵装データがありません。", this);
                return;
            }
            _playerId = playerId;
            _isMain = isMain;
            _number = number;
            _unitBehavior = unitBehavior;
            _mapUnitBehavior = unitBehavior.TacticalMapUnitBehavior;
            _pranamBehavior = pranamBehavior;
            _data = data;
            _pendingId = null;
            GetComponent<SphereCollider>().enabled = false;
            _isInitialized = true;
        }

        /// <summary>
        /// 装備の選択状態と継続効果をボードで管理します。
        /// </summary>
        protected override void Update()
        {
        }

        /// <summary>
        /// 所有Unitの状態、フェイズ、コストと同一Unitの重複発動を確認します。
        /// </summary>
        public bool CanActivate()
        {
            return _isInitialized && _data != null && _unitBehavior != null && _unitBehavior.Status.IsAlive &&
                _unitBehavior.TeamId >= 0 && isActiveAndEnabled && _pranamBehavior != null &&
                !_pranamBehavior.IsRecovering && IsSelected && _unitBehavior.MicroUnitBehavior != null &&
                !_unitBehavior.MicroUnitBehavior.IsMovementLocked && _data.ActionPointCost >= 0 && _data.PranaCost >= 0 &&
                AccelerationRegistry.IsValidSetting(_data.GroundMoveSpeed, _data.Duration, _data.RecoveryTime,
                    _data.MaximumJumpSpeedMultiplier) &&
                MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro &&
                _pranamBehavior.CanUsePranam(_data.ActionPointCost, _data.PranaCost) &&
                BoardManager.Instance != null && BoardManager.Instance.Acceleration != null &&
                !BoardManager.Instance.Acceleration.IsActive(_playerId);
        }

        /// <summary>
        /// 一度の押下から発動を要求します。
        /// </summary>
        public override void UsePranam()
        {
            if (_pendingId != null || !CanActivate())
            {
                return;
            }
            _pendingId = System.Guid.NewGuid().ToString("N");
            if (!BoardManager.Instance.Acceleration.RequestActivation(this, _playerId, _pendingId))
            {
                _pendingId = null;
            }
        }

        /// <summary>
        /// 受理された発動にだけコストを一度適用します。
        /// </summary>
        internal void ApplyActivation(string id, bool accepted)
        {
            if (_pendingId == id)
            {
                _pendingId = null;
            }
            if (!accepted || !_isInitialized)
            {
                return;
            }
            _pranamBehavior.ConsumeCosts(_playerId, _data.ActionPointCost, _data.PranaCost);
        }

        /// <summary>
        /// 自然終了と兵装切り替えによる中断の両方で、終了時の硬直を適用します。
        /// </summary>
        internal void ApplyEndRecovery(float seconds)
        {
            if (!_isInitialized)
            {
                return;
            }
            _pranamBehavior.SetRecoveryTime(IsMain, Number, seconds);
            _unitBehavior.ApplyLockMovement(seconds);
        }

        /// <summary>
        /// スロットを切り替えた瞬間に加速を終了し、同フレームの再選択でも継続させません。
        /// </summary>
        protected override void OnDisableInternal()
        {
            base.OnDisableInternal();
            if (_isInitialized)
            {
                BoardManager.Instance?.Acceleration?.CancelActivation(this, _playerId);
            }
        }
    }
}
