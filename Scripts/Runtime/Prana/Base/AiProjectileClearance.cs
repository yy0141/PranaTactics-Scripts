using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// AIの射撃判断と実際の射出で、地形に対する弾の通過余地を調べます。
    /// </summary>
    internal static class AiProjectileClearance
    {
        private const float k_FallbackLaunchOffset = 3.5f;
        private const float k_MinimumProbeRadius = 0.03f;
        private static readonly int s_wallMask = LayerMask.GetMask("Wall");

        /// <summary>
        /// 発射を要求したUnitがAI操作かどうかを確認します。
        /// </summary>
        internal static bool IsAiOwner(int playerId)
        {
            return UnitManager.Instance?.IsAIControlledUnit(playerId) == true;
        }

        /// <summary>
        /// 骨格を使用しない場合の発射位置を取得します。
        /// </summary>
        internal static Vector3 GetFallbackOrigin(Vector3 position, Vector3 forward, bool isMain)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, horizontal) * (isMain ? 1.0f : -1.0f);
            return position + (horizontal + side).normalized * k_FallbackLaunchOffset;
        }

        /// <summary>
        /// 生成点から散開点までと、散開点からの初期射線を検査します。
        /// </summary>
        internal static bool CanLaunch(PranamData data, Vector3 origin, Vector3 launch, Vector3 target)
        {
            Collider collider = data.PranamPrefab != null ? data.PranamPrefab.GetComponent<Collider>() : null;
            float radius = GetProbeRadius(collider);
            if (origin != launch && !HasClearPath(origin, launch - origin, Vector3.Distance(origin, launch), radius))
            {
                return false;
            }

            Vector3 trajectory = data.PranamPrefab != null && data.PranamPrefab.TryGetComponent<Arcus>(out _)
                ? Vector3.up * k_FallbackLaunchOffset
                : target - launch;
            return HasClearPath(launch, trajectory, trajectory.magnitude, radius);
        }

        /// <summary>
        /// 壁に重なった発射点と、弾の幅を含む進行方向の壁を検出します。
        /// </summary>
        internal static bool HasClearPath(Vector3 origin, Vector3 direction, float distance, float radius)
        {
            if (Physics.CheckSphere(origin, radius, s_wallMask, QueryTriggerInteraction.Collide))
            {
                return false;
            }

            return distance <= 0.001f || direction.sqrMagnitude <= 0.000001f ||
                !Physics.SphereCast(origin, radius, direction.normalized, out _, distance, s_wallMask,
                    QueryTriggerInteraction.Collide);
        }

        /// <summary>
        /// 発射位置からの初期射線を、直射またはArcusの上昇に合わせて確認します。
        /// </summary>
        internal static bool HasClearPreparationLane(Vector3 origin, Vector3 target, float radius, float riseClearance)
        {
            Vector3 direction = riseClearance > 0.0f
                ? Vector3.up * (Mathf.Max(0.0f, target.y - origin.y) + riseClearance)
                : target - origin;
            return HasClearPath(origin, direction, direction.magnitude, radius);
        }

        /// <summary>
        /// 弾のコライダーの幅を反映した球形プローブの半径を返します。
        /// </summary>
        internal static float GetProbeRadius(Collider collider)
        {
            if (collider is SphereCollider sphere)
            {
                Vector3 scale = sphere.transform.lossyScale;
                return Mathf.Max(k_MinimumProbeRadius, sphere.radius *
                    Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            }

            if (collider is BoxCollider box)
            {
                Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
                return Mathf.Max(k_MinimumProbeRadius, Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f);
            }

            return k_MinimumProbeRadius;
        }
    }
}
