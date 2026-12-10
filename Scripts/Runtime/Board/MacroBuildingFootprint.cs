using System;
using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// 建物単位の屋根形状から中央の表示位置と対応する床の高さを求めます。
    /// </summary>
    public sealed class MacroBuildingFootprint
    {
        /// <summary>
        /// 屋根の投影三角形を所有します。
        /// </summary>
        private readonly List<Vector3> _triangles;

        /// <summary>
        /// 三角形内部の辺を除いた屋根外周です。
        /// </summary>
        private readonly List<(Vector3 First, Vector3 Second)> _boundary;

        public string Name { get; }
        public Vector3 Center { get; }
        public int Floor { get; }

        /// <summary>
        /// 独立した建物の屋根形状を受け取り、表示情報を計算します。
        /// </summary>
        /// <param name="triangles">
        /// ワールド座標へ投影した屋根三角形です。3頂点ずつ指定します。
        /// </param>
        public MacroBuildingFootprint(string name, List<Vector3> triangles,
            List<(Vector3 First, Vector3 Second)> boundary,
            IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            if (triangles == null || triangles.Count < 3 || triangles.Count % 3 != 0)
            {
                throw new ArgumentException("屋根三角形を指定してください。", nameof(triangles));
            }

            Name = name;
            _triangles = new List<Vector3>(triangles);
            _boundary = new List<(Vector3, Vector3)>(boundary);
            Center = CalculateCenter();
            Floor = ResolveFloor(cells);
        }

        /// <summary>
        /// 指定したワールド位置がこの建物の屋根に含まれるか確認します。
        /// </summary>
        public bool Contains(Vector3 point)
        {
            for (int index = 0; index < _triangles.Count; index += 3)
            {
                Vector3 first = _triangles[index];
                Vector3 second = _triangles[index + 1];
                Vector3 third = _triangles[index + 2];
                float sideA = Vector3.Cross(second - first, point - first).y;
                float sideB = Vector3.Cross(third - second, point - second).y;
                float sideC = Vector3.Cross(first - third, point - third).y;
                if ((sideA >= -0.0001f && sideB >= -0.0001f && sideC >= -0.0001f) ||
                    (sideA <= 0.0001f && sideB <= 0.0001f && sideC <= 0.0001f))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 屋根内の床データの多数決で高さを決め、セルがない小さな建物では最寄りの高台を参照します。
        /// </summary>
        private int ResolveFloor(IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            var counts = new Dictionary<int, int>();
            int floor = 0;
            int highestCount = 0;
            float closestDistance = float.PositiveInfinity;
            int closestFloor = 0;
            foreach (HexCell cell in cells.Values)
            {
                if (cell == null || cell.GetFloor() <= 0)
                {
                    continue;
                }

                Vector3 position = cell.transform.position;
                float distance = (position - Center).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestFloor = cell.GetFloor();
                }

                if (!Contains(position))
                {
                    continue;
                }

                counts.TryGetValue(cell.GetFloor(), out int count);
                count++;
                counts[cell.GetFloor()] = count;
                if (count > highestCount)
                {
                    highestCount = count;
                    floor = cell.GetFloor();
                }
            }

            return highestCount > 0 ? floor : closestFloor;
        }

        /// <summary>
        /// 面積重心を基本とし、凹型の屋根では外周から余白を取れる中央へ補正します。
        /// </summary>
        private Vector3 CalculateCenter()
        {
            var bounds = new Bounds(_triangles[0], Vector3.zero);
            Vector3 centroid = Vector3.zero;
            float totalArea = 0.0f;
            for (int index = 0; index < _triangles.Count; index += 3)
            {
                Vector3 first = _triangles[index];
                Vector3 second = _triangles[index + 1];
                Vector3 third = _triangles[index + 2];
                float area = Mathf.Abs(Vector3.Cross(second - first, third - first).y);
                centroid += (first + second + third) / 3.0f * area;
                totalArea += area;
                bounds.Encapsulate(first);
                bounds.Encapsulate(second);
                bounds.Encapsulate(third);
            }

            centroid /= Mathf.Max(0.0001f, totalArea);
            if (Contains(centroid) && BoundaryDistance(centroid) >= Mathf.Min(bounds.size.x, bounds.size.z) * 0.15f)
            {
                return centroid;
            }

            Vector3 best = (_triangles[0] + _triangles[1] + _triangles[2]) / 3.0f;
            float bestScore = float.NegativeInfinity;
            float step = Mathf.Max(bounds.size.x, bounds.size.z) / 24.0f;
            for (float positionX = bounds.min.x; positionX <= bounds.max.x; positionX += step)
            {
                for (float positionZ = bounds.min.z; positionZ <= bounds.max.z; positionZ += step)
                {
                    var candidate = new Vector3(positionX, centroid.y, positionZ);
                    if (!Contains(candidate))
                    {
                        continue;
                    }

                    float score = BoundaryDistance(candidate) - Vector3.Distance(candidate, centroid) * 0.05f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// 屋根外周からの最短距離を取得します。
        /// </summary>
        private float BoundaryDistance(Vector3 point)
        {
            if (_boundary.Count == 0)
            {
                return 0.0f;
            }

            float closest = float.PositiveInfinity;
            foreach ((Vector3 first, Vector3 second) in _boundary)
            {
                Vector3 edge = second - first;
                float ratio = Mathf.Clamp01(Vector3.Dot(point - first, edge) / Mathf.Max(0.0001f, edge.sqrMagnitude));
                closest = Mathf.Min(closest, Vector3.Distance(point, first + edge * ratio));
            }

            return closest;
        }
    }
}
