using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 発動時に同じ床の円形範囲内にいる敵全員へ移動停止を付与します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityRestraintTrap : TrapperPranaBase
    {
        private GravityRestraintTrapperPranamData _data;

        protected override bool RequiresLivingEnemyTarget => false;

        /// <summary>
        /// 設置時の固定データを取得します。
        /// </summary>
        protected override void OnInitialized()
        {
            _data = TrapData as GravityRestraintTrapperPranamData ?? Definition as GravityRestraintTrapperPranamData;
        }

        /// <summary>
        /// 起動地点に短い収縮演出を表示します。
        /// </summary>
        protected override void OnTrapActivated(UnitBehavior target)
        {
            if (_data != null && _data.EffectProfile != null)
            {
                BoardManager board = BoardManager.Instance;
                HexCell cell = board != null ? board.GetMicroPhaseHexCell(PlacementCoordinate.x, PlacementCoordinate.y) : null;
                Vector3 surface = TrapEffectSurface.Resolve(cell, transform.position, out Vector3 normal);
                GravityRestraintEffectManager.GetOrCreate(gameObject.scene).PlayActivate(
                    surface, _data.EffectProfile, _data.EffectRadius);
            }
        }

        /// <summary>
        /// 受信済みの発動結果を適用し、ネットワークへ再送信しません。
        /// </summary>
        protected override void ApplyTrapEffect(UnitBehavior target)
        {
            BoardManager board = BoardManager.Instance;
            UnitManager units = UnitManager.Instance;
            if (_data == null || board == null || units == null)
            {
                return;
            }
            HexCell placement = board.GetMicroPhaseHexCell(PlacementCoordinate.x, PlacementCoordinate.y);
            if (placement == null)
            {
                return;
            }
            Vector3 origin = TrapEffectSurface.Resolve(placement, transform.position, out Vector3 normal);
            foreach (UnitBehavior unit in units.GetAllUnitBehaviors())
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
                HexCell cell = board.GetMicroPhaseHexCell(coordinate.x, coordinate.y);
                Vector3 offset = micro.transform.position - origin;
                if (cell == null || cell.GetFloor() != placement.GetFloor() ||
                    new Vector2(offset.x, offset.z).sqrMagnitude > _data.EffectRadius * _data.EffectRadius)
                {
                    continue;
                }
                if (TrapShieldDefense.Prepare(unit, origin).Count == 0)
                {
                    unit.ApplyGravityRestraint(_data.RestraintDuration, _data.EffectProfile, _data.EffectRadius);
                }
            }
        }
    }
}
