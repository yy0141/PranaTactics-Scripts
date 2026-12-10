using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Unit
{
    /// <summary>
    /// 観測者に向いた身体の面を等面積に分け、露出率を検査する点を生成します。
    /// </summary>
    public static class BodyVisibilitySamples
    {
        private const int k_Columns = 4;
        private const int k_Rows = 8;

        public static int SampleCount => k_Columns * k_Rows;

        /// <summary>
        /// 身体のBounds内へ横4列・縦8行の中心点を配置します。
        /// </summary>
        /// <remarks>
        /// 最終描画ピクセルではなく身体範囲の幾何学的な近似です。
        /// 境界上の点を避けることで、ちょうど半身が露出した場合は16点を視認できます。
        /// </remarks>
        public static void Collect(Bounds bounds, Vector3 observer, List<Vector3> samples)
        {
            samples.Clear();
            Vector3 direction = bounds.center - observer;
            direction.y = 0.0f;
            Vector3 right = direction.sqrMagnitude > 0.0001f
                ? Vector3.Cross(Vector3.up, direction.normalized)
                : Vector3.right;
            float halfWidth = Mathf.Abs(right.x) * bounds.extents.x + Mathf.Abs(right.z) * bounds.extents.z;

            for (int row = 0; row < k_Rows; row++)
            {
                for (int column = 0; column < k_Columns; column++)
                {
                    float horizontal = ((column + 0.5f) / k_Columns * 2.0f - 1.0f) * halfWidth;
                    float height = bounds.min.y + bounds.size.y * (row + 0.5f) / k_Rows;
                    Vector3 point = bounds.center + right * horizontal;
                    point.y = height;
                    samples.Add(point);
                }
            }
        }

        /// <summary>
        /// 不正な値を除外し、指定された割合以上の検査点が視認されているか確認します。
        /// </summary>
        public static bool HasRequiredVisibility(int visibleCount, float minimumFraction)
        {
            return minimumFraction > 0.0f && minimumFraction <= 1.0f &&
                visibleCount >= 0 && visibleCount <= SampleCount &&
                visibleCount >= Mathf.CeilToInt(SampleCount * minimumFraction);
        }
    }
}
