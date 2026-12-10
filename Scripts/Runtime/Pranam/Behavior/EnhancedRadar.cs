using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 通常入力から強化レーダーの発動を要求し、確定したコストと硬直を適用します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnhancedRadar : PranamBase
    {
        /// <summary>
        /// 発動データとホストの裁定を待つ要求です。
        /// </summary>
        private EnhancedRadarPranamData _data;
        private string _pendingId;

        public EnhancedRadarPranamData Data => _data;
        public override bool CanUseHold => false;

        /// <summary>
        /// 兵装スロットへ接続し、攻撃用の範囲検出を無効化します。
        /// </summary>
        public override void Initialize(int playerId, bool isMain, int number, UnitBehavior unitBehavior,
            PranamBehavior pranamBehavior, PranamData pranamData, int startAngle)
        {
            _isInitialized = false;
            if (unitBehavior == null || pranamBehavior == null || pranamData is not EnhancedRadarPranamData data)
            {
                Debug.LogError("強化レーダーの初期化に必要なUnitと兵装データがありません。", this);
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
        /// 装備切り替えに依存する更新を行わず、継続効果をボードへ委譲します。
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
                !_pranamBehavior.IsRecovering && _data.ActionPointCost >= 0 && _data.PranaCost >= 0 &&
                RadarScanRegistry.IsValidSetting(_data.Radius, _data.Duration, _data.RecoveryTime) &&
                MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro &&
                _pranamBehavior.CanUsePranam(_data.ActionPointCost, _data.PranaCost) &&
                BoardManager.Instance != null && BoardManager.Instance.Radars != null &&
                !BoardManager.Instance.Radars.IsActive(_playerId);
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
            if (!BoardManager.Instance.Radars.RequestActivation(this, _playerId, _pendingId))
            {
                _pendingId = null;
            }
        }

        /// <summary>
        /// 受理された発動にだけコストと発動時の硬直を一度適用します。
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
            _pranamBehavior.SetRecoveryTime(IsMain, Number, _data.RecoveryTime);
            _unitBehavior.ApplyLockMovement(_data.RecoveryTime);
        }
    }
}
