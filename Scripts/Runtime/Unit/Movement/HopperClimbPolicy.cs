using System;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 通常登坂とホッパーを必要とする登坂を分け、支払い条件を検証します。
    /// </summary>
    public static class HopperClimbPolicy
    {
        /// <summary>
        /// 現在の残量で利用できる登坂上限を計算します。装備数は加算しません。
        /// </summary>
        public static int ResolveMaximum(int normalMaximum, int hopperMaximum, bool equipped, int pranaCost, float health)
        {
            normalMaximum = Math.Max(0, normalMaximum);
            return equipped && CanAfford(pranaCost, health) ? Math.Max(normalMaximum, hopperMaximum) : normalMaximum;
        }

        /// <summary>
        /// 通常の上限を超える上昇だけに、未払いのプラーナを要求します。
        /// </summary>
        public static bool TryGetCost(int fromFloor, int toFloor, int normalMaximum, int hopperMaximum,
            bool equipped, int pranaCost, float health, bool alreadyPaid, out int cost)
        {
            cost = 0;
            long rise = (long)toFloor - fromFloor;
            if (rise <= Math.Max(0, normalMaximum))
            {
                return true;
            }
            if (!equipped || rise > hopperMaximum || pranaCost < 0 || (!alreadyPaid && !CanAfford(pranaCost, health)))
            {
                return false;
            }
            cost = alreadyPaid ? 0 : pranaCost;
            return true;
        }

        /// <summary>
        /// 不正な残量やコストを拒否し、既存兵装と同じ支払い条件を適用します。
        /// </summary>
        private static bool CanAfford(int cost, float health)
        {
            return cost >= 0 && !float.IsNaN(health) && !float.IsInfinity(health) && health >= cost;
        }
    }
}
