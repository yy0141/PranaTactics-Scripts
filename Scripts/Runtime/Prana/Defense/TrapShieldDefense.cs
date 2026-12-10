using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 罠の対象ごとに自動防御を準備し、向きや位置を問わず所有シールドを取得します。
    /// </summary>
    internal static class TrapShieldDefense
    {
        /// <summary>
        /// 生存対象の選択中パルマを展開してから、防御に使えるシールドを返します。
        /// </summary>
        internal static IReadOnlyList<ShieldPranaBase> Prepare(UnitBehavior unit, Vector3 origin)
        {
            var shields = new List<ShieldPranaBase>();
            if (unit == null || unit.GetUnitStatus() == null || !unit.GetUnitStatus().IsAlive)
            {
                return shields;
            }

            PranamBehavior[] behaviors = unit.GetComponentsInChildren<PranamBehavior>(true);
            foreach (PranamBehavior behavior in behaviors)
            {
                if (behavior.OwnerPlayerId == unit.PlayerId)
                {
                    behavior.CollectTrapShields(shields);
                }
            }

            if (shields.Count > 0)
            {
                return shields;
            }

            foreach (PranamBehavior behavior in behaviors)
            {
                if (behavior.OwnerPlayerId != unit.PlayerId)
                {
                    continue;
                }

                behavior.ApplyTrapDefense(origin);
                behavior.CollectTrapShields(shields);
                if (shields.Count > 0)
                {
                    break;
                }
            }

            return shields;
        }
    }
}
