using System;

namespace PranaTactics.Board
{
    /// <summary>
    /// ボード生成と兵装射程で共用するセルの配置寸法を計算します。
    /// </summary>
    /// <remarks>
    /// 既存ボードの配置式を保持します。角度値は既存実装と同じく
    /// ラジアンとして計算し、隣接する同列セルの中心間距離を1マスとします。
    /// </remarks>
    public static class BoardCellGeometry
    {
        /// <summary>
        /// 横方向の配置間隔に適用する倍率です。
        /// </summary>
        private const float k_HorizontalSpacingMultiplier = 0.95f;

        /// <summary>
        /// 行方向の配置間隔に適用する倍率です。
        /// </summary>
        private const float k_VerticalSpacingMultiplier = 1.8f;

        /// <summary>
        /// 既存の配置式で使用する角度値です。
        /// </summary>
        private const float k_HexagonAngle = 60.0f;

        /// <summary>
        /// 横方向の配置間隔を計算します。
        /// </summary>
        public static float GetHorizontalSpacing(float scale)
        {
            return scale * k_HorizontalSpacingMultiplier;
        }

        /// <summary>
        /// 座標の行番号1つ分の配置間隔を計算します。
        /// </summary>
        public static float GetVerticalSpacing(float scale)
        {
            return scale * (float)Math.Sin(k_HexagonAngle) * k_VerticalSpacingMultiplier;
        }

        /// <summary>
        /// 同列で隣接するセルの中心間距離へマス数を変換します。
        /// </summary>
        /// <param name="cellCount">
        /// 原点からの射程を表すマス数です。小数も使用できます。
        /// </param>
        /// <param name="scale">
        /// ボード生成に使用する基準スケールです。
        /// </param>
        public static float CellsToDistance(float cellCount, float scale)
        {
            if (float.IsNaN(cellCount) || float.IsInfinity(cellCount) ||
                float.IsNaN(scale) || float.IsInfinity(scale) ||
                cellCount < 0.0f || scale <= 0.0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cellCount),
                    "マス数は有限の非負値、ボードスケールは有限の正値が必要です。");
            }

            return cellCount * Math.Abs(GetVerticalSpacing(scale)) * 2.0f;
        }
    }
}
