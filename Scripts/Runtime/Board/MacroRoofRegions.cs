using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// 床データを同じ高さで連続する屋根領域へ分割します。
    /// </summary>
    public static class MacroRoofRegions
    {
        /// <summary>
        /// ヘックス座標での隣接6方向です。
        /// </summary>
        private static readonly Vector2Int[] s_offsets =
        {
            new(0, -2), new(-1, -1), new(1, -1),
            new(-1, 1), new(1, 1), new(0, 2)
        };

        /// <summary>
        /// 地面を除き、同じ高さの隣接セルを幅優先でまとめます。
        /// </summary>
        public static IReadOnlyList<IReadOnlyList<Vector2Int>> Find(
            IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            var regions = new List<IReadOnlyList<Vector2Int>>();
            var visited = new HashSet<Vector2Int>();
            var queue = new Queue<Vector2Int>();
            foreach (KeyValuePair<Vector2Int, HexCell> entry in cells)
            {
                if (entry.Value == null || entry.Value.GetFloor() <= 0 || !visited.Add(entry.Key))
                {
                    continue;
                }

                int floor = entry.Value.GetFloor();
                var region = new List<Vector2Int>();
                queue.Enqueue(entry.Key);
                while (queue.Count > 0)
                {
                    Vector2Int coordinate = queue.Dequeue();
                    region.Add(coordinate);
                    foreach (Vector2Int offset in s_offsets)
                    {
                        Vector2Int neighbor = coordinate + offset;
                        if (cells.TryGetValue(neighbor, out HexCell cell) && cell != null &&
                            cell.GetFloor() == floor && visited.Add(neighbor))
                        {
                            queue.Enqueue(neighbor);
                        }
                    }
                }

                regions.Add(region.AsReadOnly());
            }

            return regions.AsReadOnly();
        }

        /// <summary>
        /// 重心に近く、必ず屋根領域に含まれる表示位置を選びます。
        /// </summary>
        public static Vector2Int FindAnchor(IReadOnlyList<Vector2Int> region,
            IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            Vector3 center = Vector3.zero;
            foreach (Vector2Int coordinate in region)
            {
                center += cells[coordinate].transform.position;
            }

            center /= region.Count;
            Vector2Int anchor = region[0];
            float closest = float.PositiveInfinity;
            foreach (Vector2Int coordinate in region)
            {
                float distance = (cells[coordinate].transform.position - center).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    anchor = coordinate;
                }
            }

            return anchor;
        }
    }
}
