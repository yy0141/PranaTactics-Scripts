using UnityEngine;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 観測済みの敵の密集と拘束状態から、イラプトなどの範囲攻撃を評価します。
    /// </summary>
    internal static class AiAreaAttackPolicy
    {
        /// <summary>
        /// 主標的の周辺で爆風を受ける観測対象の価値を加算します。
        /// </summary>
        internal static float Evaluate(AiWeaponProfile weapon, AiWeaponSelectionContext context)
        {
            if (weapon == null || weapon.AreaRadius <= 0.0f || context?.ObservedEnemies == null)
            {
                return 0.0f;
            }

            AiPublicUnitState target = null;
            foreach (AiPublicUnitState enemy in context.ObservedEnemies)
            {
                if (enemy != null && enemy.PlayerId == context.TargetPlayerId && enemy.IsAlive &&
                    enemy.ContactState >= AiContactState.MapTracked)
                {
                    target = enemy;
                    break;
                }
            }

            if (target == null)
            {
                return 0.0f;
            }

            float utility = target.IsGravityRestrained ? 12.0f : 0.0f;
            foreach (AiPublicUnitState enemy in context.ObservedEnemies)
            {
                if (enemy == null || enemy.IsAlly || !enemy.IsAlive || enemy.PlayerId == target.PlayerId ||
                    enemy.ContactState < AiContactState.MapTracked)
                {
                    continue;
                }

                float distance = Vector3.Distance(target.MapWorldPosition, enemy.MapWorldPosition);
                float falloff = Mathf.Clamp01(1.0f - distance / weapon.AreaRadius);
                utility += falloff * Mathf.Min(30.0f, weapon.ExpectedDamage * 0.10f);
            }

            return Mathf.Min(60.0f, utility);
        }
    }
}
