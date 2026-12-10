using System;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// 敵味方で共通のアイコンサイズと、行動力パネルの配置可能な中心位置を計算します。
    /// </summary>
    internal static class TeamRosterLayout
    {
        /// <summary>
        /// 最小サイズを下回る場合に敵だけを2行へ分け、共通の最大サイズを再計算します。
        /// </summary>
        /// <param name="availableWidth">
        /// 行動力パネルとパネル間余白を除いた、両陣営で共有する幅です。
        /// </param>
        /// <param name="minimumSize">
        /// 2行へ切り替える基準です。2行でも収まらない場合はこの値未満への縮小を許可します。
        /// </param>
        public static TeamRosterRowLayout CalculateRows(
            float availableWidth,
            int allyCount,
            int enemyCount,
            float maximumSize,
            float minimumSize,
            float preferredSpacing)
        {
            allyCount = Math.Max(0, allyCount);
            enemyCount = Math.Max(0, enemyCount);
            availableWidth = Math.Max(0.0f, availableWidth);
            int enemyColumns = enemyCount;
            float spacing = CalculateSpacing(availableWidth, allyCount, enemyColumns, preferredSpacing);
            float size = CalculateIconSize(availableWidth, allyCount, enemyColumns, maximumSize, spacing);
            if (enemyCount > 1 && size < Math.Max(0.0f, minimumSize))
            {
                enemyColumns = enemyCount / 2 + enemyCount % 2;
                spacing = CalculateSpacing(availableWidth, allyCount, enemyColumns, preferredSpacing);
                size = CalculateIconSize(availableWidth, allyCount, enemyColumns, maximumSize, spacing);
            }

            return new TeamRosterRowLayout(size, spacing, enemyColumns);
        }

        /// <summary>
        /// 狭い表示幅では、1列あたりの幅に合わせて間隔も縮小します。
        /// </summary>
        private static float CalculateSpacing(float availableWidth, int allyCount, int enemyColumns, float preferredSpacing)
        {
            int columns = Math.Max(1, allyCount + enemyColumns);
            return Math.Min(Math.Max(0.0f, preferredSpacing), availableWidth / columns * 0.15f);
        }

        /// <summary>
        /// 両陣営が使える合計幅から、設定された間隔を確保した最大の共通サイズを求めます。
        /// </summary>
        /// <param name="availableWidth">
        /// 行動力パネルとパネル間余白を除いた、両陣営で共有する幅です。
        /// </param>
        public static float CalculateIconSize(
            float availableWidth,
            int allyCount,
            int enemyCount,
            float maximumSize,
            float spacing)
        {
            allyCount = Math.Max(0, allyCount);
            enemyCount = Math.Max(0, enemyCount);
            int count = allyCount + enemyCount;
            maximumSize = Math.Max(0.0f, maximumSize);
            if (count == 0)
            {
                return maximumSize;
            }

            int gapCount = Math.Max(0, allyCount - 1) + Math.Max(0, enemyCount - 1);
            float iconWidth = Math.Max(0.0f, availableWidth - gapCount * Math.Max(0.0f, spacing));
            return Math.Min(maximumSize, iconWidth / count);
        }

        /// <summary>
        /// 行の両端に余分な間隔を加えず、人数と共通サイズから必要な幅を求めます。
        /// </summary>
        public static float CalculateRowWidth(int count, float iconSize, float spacing)
        {
            if (count <= 0)
            {
                return 0.0f;
            }

            return count * Math.Max(0.0f, iconSize) + (count - 1) * Math.Max(0.0f, spacing);
        }

        /// <summary>
        /// 両陣営が収まる範囲内で、画面中央に最も近い行動力パネルの中心を求めます。
        /// </summary>
        /// <param name="leftExtent">
        /// 行動力パネルの中心から味方列の外端までの距離です。
        /// </param>
        /// <param name="rightExtent">
        /// 行動力パネルの中心から敵列の外端までの距離です。
        /// </param>
        public static float CalculatePanelCenter(
            float left,
            float right,
            float preferredCenter,
            float leftExtent,
            float rightExtent)
        {
            float minimumCenter = left + leftExtent;
            float maximumCenter = right - rightExtent;
            if (minimumCenter > maximumCenter)
            {
                return (minimumCenter + maximumCenter) * 0.5f;
            }

            return Math.Max(minimumCenter, Math.Min(maximumCenter, preferredCenter));
        }
    }

    internal readonly struct TeamRosterRowLayout
    {
        public float IconSize { get; }
        public float Spacing { get; }
        public int EnemyColumns { get; }

        /// <summary>
        /// 敵味方の共通サイズと間隔、および敵の上段人数を保持します。
        /// </summary>
        public TeamRosterRowLayout(float iconSize, float spacing, int enemyColumns)
        {
            IconSize = iconSize;
            Spacing = spacing;
            EnemyColumns = enemyColumns;
        }
    }
}
