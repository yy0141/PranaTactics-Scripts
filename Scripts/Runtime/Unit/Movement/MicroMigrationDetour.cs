using System;
using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 通行可能なマスを歩数順に探索し、元の経路へ最短で合流する区間を求めます。
    /// </summary>
    internal static class MicroMigrationDetour
    {
        /// <summary>
        /// 到達までの歩数、登坂費用と復元用の親を保持します。
        /// </summary>
        private sealed class Node
        {
            public Vector2Int Cell;
            public int Steps;
            public long Prana;
            public Node Parent;
        }

        /// <summary>
        /// 合流までの歩数が最少の経路を返します。同じ歩数なら元の経路の手前へ合流します。
        /// </summary>
        /// <param name="getStepCost">
        /// 通行可能な隣接マス間の登坂費用です。通行不可なら<c>null</c>です。
        /// </param>
        /// <param name="mergeSteps">
        /// 合流時に消化する元の経路のマス数です。合流マスを含みます。
        /// </param>
        internal static bool TryFind(Vector2Int start, IReadOnlyList<Vector2Int> originalPath, int maximumSteps,
            float currentPrana, Func<Vector2Int, IEnumerable<Vector2Int>> getNeighbors, Predicate<Vector2Int> canEnter,
            Func<Vector2Int, Vector2Int, int?> getStepCost, List<Vector2Int> path, out int mergeSteps)
        {
            path.Clear();
            mergeSteps = 0;
            var goals = new Dictionary<Vector2Int, int>();
            for (int index = 0; index < originalPath.Count; index++)
            {
                Vector2Int cell = originalPath[index];
                if (cell != start && canEnter(cell))
                {
                    goals.TryAdd(cell, index + 1);
                }
            }

            if (goals.Count == 0 || maximumSteps <= 0)
            {
                return false;
            }

            var queue = new Queue<Node>();
            var cheapestPrana = new Dictionary<Vector2Int, long> { { start, 0 } };
            queue.Enqueue(new Node { Cell = start });
            Node best = null;

            while (queue.Count > 0)
            {
                Node current = queue.Dequeue();
                if (best != null && current.Steps > best.Steps)
                {
                    break;
                }

                if (goals.TryGetValue(current.Cell, out int goalSteps) && (best == null || goalSteps < mergeSteps))
                {
                    best = current;
                    mergeSteps = goalSteps;
                }

                if (best != null || current.Steps >= maximumSteps)
                {
                    continue;
                }

                foreach (Vector2Int next in getNeighbors(current.Cell))
                {
                    if ((cheapestPrana.TryGetValue(next, out long previousPrana) && previousPrana <= current.Prana) ||
                        !canEnter(next) || getStepCost(current.Cell, next) is not int stepCost)
                    {
                        continue;
                    }

                    long totalPrana = current.Prana + stepCost;
                    if ((totalPrana > 0 && totalPrana >= currentPrana) ||
                        (cheapestPrana.TryGetValue(next, out previousPrana) && previousPrana <= totalPrana))
                    {
                        continue;
                    }

                    cheapestPrana[next] = totalPrana;
                    queue.Enqueue(new Node
                    {
                        Cell = next,
                        Steps = current.Steps + 1,
                        Prana = totalPrana,
                        Parent = current
                    });
                }
            }

            if (best == null)
            {
                return false;
            }

            for (Node current = best; current.Parent != null; current = current.Parent)
            {
                path.Add(current.Cell);
            }

            path.Reverse();
            return true;
        }
    }
}
