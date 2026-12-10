using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 円形パルスを放ち、範囲内の敵のステルスを一定時間妨害する設置罠です。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StealthBreakTrap : TrapperPranaBase
    {
        private StealthBreakTrapperPranamData _data;

        protected override bool RequiresLivingEnemyTarget => false;

        /// <summary>
        /// 所有者が不在の受信側でもPrefabの固定設定から兵装データを取得します。
        /// </summary>
        protected override void OnInitialized()
        {
            _data = TrapData as StealthBreakTrapperPranamData ?? Definition as StealthBreakTrapperPranamData;
        }

        /// <summary>
        /// 発動確定時に予兆から始まる独立したVFXを生成します。
        /// </summary>
        protected override void OnTrapActivated(UnitBehavior target)
        {
            if (_data != null)
            {
                BoardManager board = BoardManager.Instance;
                HexCell cell = board != null ? board.GetMicroPhaseHexCell(PlacementCoordinate.x, PlacementCoordinate.y) : null;
                Vector3 surface = TrapEffectSurface.Resolve(cell, transform.position, out Vector3 normal);
                StealthBreakTrapEffectController.PlayTrapActivateEffect(
                    surface, _data.EffectRadius, _data.EffectProfile, gameObject.scene);
            }
        }

        /// <summary>
        /// 同じ床付近の円形範囲内にいる生存敵へ、発動時点で干渉を適用します。
        /// </summary>
        /// <remarks>
        /// 判定はホストが確定した発動イベントに従います。リングは範囲を示す表示で、
        /// 波面による追加判定や受信側からの再送信は行いません。
        /// </remarks>
        protected override void ApplyTrapEffect(UnitBehavior target)
        {
            BoardManager board = BoardManager.Instance;
            if (_data == null || UnitManager.Instance == null || board == null)
            {
                return;
            }
            HexCell placementCell = board.GetMicroPhaseHexCell(PlacementCoordinate.x, PlacementCoordinate.y);
            if (placementCell == null)
            {
                return;
            }
            foreach (UnitBehavior unit in UnitManager.Instance.GetAllUnitBehaviors())
            {
                if (unit == null || unit.GetTeamId() < 0 || unit.GetTeamId() == OwnerTeamId ||
                    unit.GetUnitStatus() == null || !unit.GetUnitStatus().IsAlive)
                {
                    continue;
                }
                MicroUnitBehavior micro = unit.GetMicroUnitBehavior();
                if (micro == null || !micro.gameObject.activeInHierarchy)
                {
                    continue;
                }
                Vector2Int coordinate = micro.GetCurrentCoordinate();
                HexCell targetCell = board.GetMicroPhaseHexCell(coordinate.x, coordinate.y);
                if (targetCell == null || targetCell.GetFloor() != placementCell.GetFloor())
                {
                    continue;
                }
                Vector3 offset = micro.transform.position - transform.position;
                if (new Vector2(offset.x, offset.z).sqrMagnitude > _data.EffectRadius * _data.EffectRadius)
                {
                    continue;
                }
                if (TrapShieldDefense.Prepare(unit, transform.position).Count > 0)
                {
                    continue;
                }

                unit.ApplyStealthSuppression(_data.DebuffDuration);
                StealthBreakTargetEffect.PlayHitRevealEffect(unit, _data.DebuffDuration, _data.EffectProfile);
            }
        }
    }
}
