using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 手元の中心球の内側に、弾の発射位置を球状に分布させます。
    /// </summary>
    public static class ShooterVolleyLayout
    {
        public const int k_ProjectileCount = 30;
        private const float k_GoldenAngle = 2.39996323f;
        private const float k_LaunchRadiusPerDiameter = 0.32f;

        /// <summary>
        /// 中心球からの発射位置のオフセットを取得します。
        /// </summary>
        public static Vector3 GetLaunchOffset(int projectileIndex, float chargeDiameter)
        {
            float vertical = 1.0f - 2.0f * ((projectileIndex + 0.5f) / k_ProjectileCount);
            float horizontal = Mathf.Sqrt(1.0f - vertical * vertical);
            float angle = projectileIndex * k_GoldenAngle;
            return new Vector3(Mathf.Cos(angle) * horizontal, vertical, Mathf.Sin(angle) * horizontal) *
                (chargeDiameter * k_LaunchRadiusPerDiameter);
        }

        /// <summary>
        /// Spread Angleを円錐の全角とし、指定方向の周りにランダムな変位を返します。
        /// </summary>
        internal static Vector3 ApplyRandomSpread(Vector3 displacement, float spreadAngle)
        {
            return spreadAngle > 0.0f
                ? ApplySpread(displacement, spreadAngle, Random.value, Random.value)
                : displacement;
        }

        /// <summary>
        /// 0から1までの独立したサンプルを使い、円錐内の立体角に対して一様に方向を選びます。
        /// </summary>
        public static Vector3 ApplySpread(Vector3 displacement, float spreadAngle, float radialSample, float azimuthSample)
        {
            if (spreadAngle <= 0.0f || displacement.sqrMagnitude == 0.0f)
            {
                return displacement;
            }

            float halfAngle = Mathf.Min(spreadAngle * 0.5f, 180.0f) * Mathf.Deg2Rad;
            float axial = Mathf.Lerp(1.0f, Mathf.Cos(halfAngle), radialSample);
            float radial = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - axial * axial));
            float azimuth = azimuthSample * (2.0f * Mathf.PI);
            Vector3 localDirection = new Vector3(radial * Mathf.Cos(azimuth), radial * Mathf.Sin(azimuth), axial);
            return Quaternion.FromToRotation(Vector3.forward, displacement) * localDirection * displacement.magnitude;
        }
    }
}
