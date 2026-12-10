using System;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 表示名やキャラクターロールに依存せず、補助兵装に使える資源と効果の有用性を判断します。
    /// </summary>
    internal static class AiOptionTacticsPolicy
    {
        /// <summary>
        /// 行動後の移動用行動力と、生存に必要なプラーナを残せるか確認します。
        /// </summary>
        internal static bool CanSpend(int actionPoints, int actionCost, float prana, float maximumPrana,
            float pranaCost, int movementReserve)
        {
            return actionCost >= 0 && movementReserve >= 0 && actionPoints >= (long)actionCost + movementReserve &&
                pranaCost >= 0.0f && !float.IsInfinity(pranaCost) && !float.IsInfinity(prana) && prana > pranaCost &&
                maximumPrana > 0.0f && !float.IsInfinity(maximumPrana) &&
                prana - pranaCost + 0.0001f >= maximumPrana * 0.15f;
        }

        /// <summary>
        /// 経路の残距離から、終了後の硬直を含めても移動時間を短縮できるか推定します。
        /// </summary>
        internal static bool ShouldAccelerate(float normalSpeed, float boostedSpeed, float duration,
            float recovery, float routeDistance)
        {
            if (!(normalSpeed > 0.0f) || !(boostedSpeed > normalSpeed) || !(duration > 0.0f) ||
                !(recovery >= 0.0f) || !(routeDistance > 0.0f) ||
                float.IsInfinity(normalSpeed) || float.IsInfinity(boostedSpeed) ||
                float.IsInfinity(duration) || float.IsInfinity(recovery) || float.IsInfinity(routeDistance))
            {
                return false;
            }
            float distance = Math.Min(routeDistance, boostedSpeed * duration);
            float savedSeconds = distance / normalSpeed - distance / boostedSpeed - recovery;
            return savedSeconds >= 0.25f;
        }

        /// <summary>
        /// 観測済みの過去位置が索敵範囲に含まれるかを、水平距離だけで判定します。
        /// </summary>
        internal static bool IsSearchPositionInRange(float deltaX, float deltaZ, float radius)
        {
            return radius > 0.0f && !float.IsInfinity(radius) &&
                (double)deltaX * deltaX + (double)deltaZ * deltaZ <= (double)radius * radius;
        }

        /// <summary>
        /// 移動攻撃や観測済みの攻撃回避では、硬直を含む到着時間より現在の加速を優先します。
        /// </summary>
        internal static bool ShouldAccelerateInCombat(float normalSpeed, float boostedSpeed, float routeDistance,
            bool hasMovingAttack, bool hasEvasionThreat)
        {
            return normalSpeed > 0.0f && boostedSpeed > normalSpeed && !float.IsInfinity(boostedSpeed) &&
                !float.IsInfinity(routeDistance) && routeDistance > normalSpeed * 0.15f &&
                (hasMovingAttack || hasEvasionThreat);
        }

        /// <summary>
        /// 隠密と併用するデコイは移動・離脱・圧力下で使い、単体では敵から見えない移動中を選びます。
        /// </summary>
        internal static bool ShouldDeployDecoy(bool hasLivingEnemy, bool hasObscura, bool isEnemyVisible,
            bool isMoving, bool isUnderPressure)
        {
            return hasLivingEnemy && (hasObscura ? isMoving || isUnderPressure : !isEnemyVisible && isMoving);
        }

        /// <summary>
        /// アルトゥスで確保できる高台と、敵の上方から接敵できる位置を評価します。
        /// </summary>
        internal static float EvaluateAltitudePosition(int normalClimb, int maximumClimb, int startFloor,
            int destinationFloor, int targetFloor, bool isInCombatRange, float danger)
        {
            if (maximumClimb <= normalClimb || destinationFloor <= startFloor || destinationFloor <= targetFloor)
            {
                return 0.0f;
            }
            int heightAdvantage = Math.Min(3, destinationFloor - targetFloor);
            float exclusiveRoof = destinationFloor - targetFloor > normalClimb ? 16.0f : 0.0f;
            return Math.Max(0.0f, heightAdvantage * 6.0f + exclusiveRoof +
                (isInCombatRange ? 14.0f : 0.0f) - Math.Max(0.0f, danger) * 0.3f);
        }
    }
}
