using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 使用入力からデコイ生成を要求し、受理された使用のコストと硬直を適用します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Decoy : PranamBase
    {
        /// <summary>
        /// 生成設定と要求の確定待ち状態です。
        /// </summary>
        private DecoyPranamData _data;
        private bool _pending;
        public DecoyPranamData Data => _data;
        public override bool CanUseHold => false;

        /// <summary>
        /// 通常の兵装スロットへ接続し、攻撃範囲の検出を無効にします。
        /// </summary>
        public override void Initialize(int playerId, bool isMain, int number, UnitBehavior unitBehavior,
            PranamBehavior pranamBehavior, PranamData pranamData, int startAngle)
        {
            _isInitialized = false;
            if (unitBehavior == null || pranamBehavior == null || pranamData is not DecoyPranamData data)
            {
                Debug.LogError("デコイの初期化に必要なUnitと兵装データがありません。", this);
                return;
            }
            _playerId = playerId;
            _isMain = isMain;
            _number = number;
            _unitBehavior = unitBehavior;
            _mapUnitBehavior = unitBehavior.TacticalMapUnitBehavior;
            _pranamBehavior = pranamBehavior;
            _data = data;
            _pending = false;
            GetComponent<SphereCollider>().enabled = false;
            _isInitialized = true;
        }

        /// <summary>
        /// 通常攻撃の対象走査を行わず、ボードのデコイ管理へ委譲します。
        /// </summary>
        protected override void Update()
        {
        }

        /// <summary>
        /// フェイズ、所有Unit、リソースと生成上限を確認します。
        /// </summary>
        public bool CanDeploy()
        {
            return _isInitialized && _data != null && _unitBehavior != null && _unitBehavior.Status.IsAlive &&
                _data.ActionPointCost >= 0 && _data.PranaCost >= 0 && _unitBehavior.TeamId >= 0 &&
                !float.IsNaN(_data.RecoveryTime) && !float.IsInfinity(_data.RecoveryTime) && _data.RecoveryTime >= 0.0f &&
                !float.IsNaN(_data.MinimumStopSeconds) && !float.IsInfinity(_data.MinimumStopSeconds) &&
                !float.IsNaN(_data.MaximumStopSeconds) && !float.IsInfinity(_data.MaximumStopSeconds) &&
                isActiveAndEnabled && _pranamBehavior != null && !_pranamBehavior.IsRecovering &&
                MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro &&
                _pranamBehavior.CanUsePranam(_data.ActionPointCost, _data.PranaCost) &&
                BoardManager.Instance != null && BoardManager.Instance.Decoys != null &&
                BoardManager.Instance.Decoys.CanDeploy(_playerId, _data.MaximumPerTurn);
        }

        /// <summary>
        /// 1回の押下につき1体の生成を要求します。
        /// </summary>
        public override void UsePranam()
        {
            if (_pending || !CanDeploy())
            {
                return;
            }
            _pending = true;
            if (!BoardManager.Instance.Decoys.RequestDeployment(this, _playerId))
            {
                _pending = false;
            }
        }

        /// <summary>
        /// 確定した生成だけに通常のコストと硬直を適用します。
        /// </summary>
        internal void ApplyDeployment(bool accepted)
        {
            _pending = false;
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
