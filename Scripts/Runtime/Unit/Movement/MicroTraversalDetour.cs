using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 指定経路の周囲だけを探索し、身体が通れる地形上の迂回区間を構築します。
    /// </summary>
    internal sealed class MicroTraversalDetour
    {
        private readonly MicroTraversalSettings _settings;
        private readonly MicroTerrainQuery _terrain;
        private readonly MicroTraversalPlanner _planner;
        private readonly List<Vector3> _route = new();
        private readonly List<MicroTraversalLeg> _segment = new();

        public MicroTraversalDetour(MicroTraversalSettings settings, MicroTerrainQuery terrain, MicroTraversalPlanner planner)
        {
            _settings = settings;
            _terrain = terrain;
            _planner = planner;
        }

        /// <summary>
        /// 経路を囲む有限の格子でA*探索を行い、目的位置へ戻れる場合だけ迂回計画を返します。
        /// </summary>
        public bool TryBuild(Vector3 from, Vector3 target, float speed, float clearance, List<MicroTraversalLeg> legs)
        {
            legs.Clear();
            float width = _settings.MaximumRouteDeviation;
            Vector3 forward = Vector3.ProjectOnPlane(target - from, Vector3.up);
            float distance = forward.magnitude;
            if (width < 0.1f || distance < 0.1f)
            {
                return false;
            }

            Vector3 side = Vector3.Cross(Vector3.up, forward / distance);
            float spacing = Mathf.Max(0.75f, _settings.Radius * 2.0f);
            int rows = Mathf.Clamp(Mathf.CeilToInt(distance / spacing), 1, 128);
            int halfColumns = Mathf.Clamp(Mathf.CeilToInt(width / spacing), 1, 9);
            int columns = halfColumns * 2 + 1;
            int count = (rows + 1) * columns;
            var points = new Vector3?[count];
            var costs = new float[count];
            var parents = new int[count];
            var closed = new bool[count];
            for (int row = 0; row <= rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int index = row * columns + column;
                    costs[index] = float.PositiveInfinity;
                    parents[index] = -1;
                    Vector3 expected = Vector3.Lerp(from, target, row / (float)rows) +
                        side * ((column - halfColumns) * width / halfColumns);
                    if (_terrain.TrySurface(expected, out Vector3 point))
                    {
                        points[index] = point;
                    }
                }
            }

            int start = halfColumns;
            int goal = rows * columns + halfColumns;
            points[start] = from;
            points[goal] = target;
            costs[start] = 0.0f;
            for (int iteration = 0; iteration < count; iteration++)
            {
                int current = FindNext(points, costs, closed, target);
                if (current < 0)
                {
                    return false;
                }

                if (current == goal)
                {
                    return BuildLegs(points, parents, goal, speed, clearance, legs);
                }

                closed[current] = true;
                int currentRow = current / columns;
                int currentColumn = current % columns;
                for (int rowOffset = -1; rowOffset <= 1; rowOffset++)
                {
                    for (int columnOffset = -1; columnOffset <= 1; columnOffset++)
                    {
                        int row = currentRow + rowOffset;
                        int column = currentColumn + columnOffset;
                        if ((rowOffset == 0 && columnOffset == 0) || row < 0 || row > rows || column < 0 || column >= columns)
                        {
                            continue;
                        }

                        int next = row * columns + column;
                        if (closed[next] || !points[next].HasValue)
                        {
                            continue;
                        }

                        Vector3 begin = points[current].Value;
                        Vector3 end = points[next].Value;
                        float cost = costs[current] + Vector3.Distance(begin, end);
                        if (cost >= costs[next] || Mathf.Abs(end.y - begin.y) > _terrain.StepHeight + _settings.Skin * 3.0f ||
                            !_terrain.CanWalk(begin, end))
                        {
                            continue;
                        }

                        costs[next] = cost;
                        parents[next] = current;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// 到着距離の下限を加えたコストが最小の、未確定地点を取得します。
        /// </summary>
        private static int FindNext(Vector3?[] points, float[] costs, bool[] closed, Vector3 target)
        {
            int next = -1;
            float best = float.PositiveInfinity;
            for (int index = 0; index < points.Length; index++)
            {
                if (closed[index] || !points[index].HasValue || float.IsPositiveInfinity(costs[index]))
                {
                    continue;
                }

                float score = costs[index] + Vector3.Distance(points[index].Value, target);
                if (score < best)
                {
                    best = score;
                    next = index;
                }
            }

            return next;
        }

        /// <summary>
        /// 探索した地形上の経路を復元し、通過可能な区間をまとめて既存の移動計画へ変換します。
        /// </summary>
        private bool BuildLegs(Vector3?[] points, int[] parents, int goal, float speed, float clearance,
            List<MicroTraversalLeg> legs)
        {
            _route.Clear();
            for (int index = goal; index >= 0; index = parents[index])
            {
                _route.Add(points[index].Value);
            }

            _route.Reverse();
            int current = 0;
            while (current < _route.Count - 1)
            {
                bool found = false;
                for (int next = _route.Count - 1; next > current; next--)
                {
                    if (!_planner.TryBuildDirect(_route[current], _route[next], Vector3.zero, speed, clearance, _segment))
                    {
                        continue;
                    }

                    legs.AddRange(_segment);
                    current = next;
                    found = true;
                    break;
                }

                if (!found)
                {
                    legs.Clear();
                    return false;
                }
            }

            return legs.Count > 0;
        }
    }
}
