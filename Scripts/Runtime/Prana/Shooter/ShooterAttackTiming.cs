using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// Shooterの構え、弾の生成、姿勢の復帰に共通の進行を定義します。
    /// </summary>
    public static class ShooterAttackTiming
    {
        public const float k_MinimumScatterDelay = 0.28f;
        public const float k_ChargeStartSeconds = 0.09f;
        public const float k_ReturnSeconds = 0.20f;
        public const float k_ReachSeconds = 0.14f;
        public const float k_PalmGenerationSeconds = 0.04f;

        /// <summary>
        /// 構え始めてから手を伸ばす割合を取得します。
        /// </summary>
        public static float ReachWeight(float elapsed)
        {
            return Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.0f, k_ReachSeconds, elapsed));
        }

        /// <summary>
        /// 発射後に残っている腕の補正の割合を取得します。
        /// </summary>
        public static float ReturnWeight(float elapsed)
        {
            return 1.0f - Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.0f, k_ReturnSeconds, elapsed));
        }
    }
}
