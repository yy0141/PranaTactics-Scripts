using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 一つの観測対象が通る可能性のある地点と、到着までの予測を保持します。
    /// </summary>
    internal sealed class AiTrapRouteSample
    {
        public Vector2Int Coordinate { get; set; }
        public float Probability { get; set; }
        public float ArrivalSeconds { get; set; }
        public bool GuardsHighGround { get; set; }
    }

    /// <summary>
    /// 観測位置から通行可能な地形だけを探索し、進行方向・味方への接近・高台への経路を予測します。
    /// </summary>
    internal sealed class AiTrapRoutePredictor
    {
        /// <summary>
        /// 予測一回あたりに調べる座標の上限です。
        /// </summary>
        private const int k_MaximumCoordinates = 96;

        /// <summary>
        /// 不確実な遠方へ予測を広げないための最大歩数です。
        /// </summary>
        private const int k_MaximumSteps = 8;

        /// <summary>
        /// 敵の非公開経路を使わず、最大三本の予測経路を生成します。
        /// </summary>
        internal IReadOnlyList<AiTrapRouteSample> Predict(IAiTrapNavigation board, Vector2Int origin,
            Vector2 direction, bool isMoving, float speed, float confidence,
            IReadOnlyList<Vector2Int> allyCoordinates, int maximumClimbHeight)
        {
            Dictionary<Vector2Int, int> steps = FindReachable(board, origin, maximumClimbHeight,
                out Dictionary<Vector2Int, Vector2Int> parents);
            (Vector2Int forward, Vector2Int approach, Vector2Int high) = SelectGoals(
                board, origin, direction, isMoving, allyCoordinates, steps);
            var samples = new Dictionary<Vector2Int, AiTrapRouteSample>();
            AddRoute(board, origin, forward, parents, steps, samples, speed, confidence * 0.85f, false);
            AddRoute(board, origin, approach, parents, steps, samples, speed, confidence * 0.65f, false);
            AddRoute(board, origin, high, parents, steps, samples, speed, confidence * 0.70f, true);
            return new List<AiTrapRouteSample>(samples.Values);
        }

        /// <summary>
        /// 高さ制限を守り、上限以内の歩数と最短経路の親座標を取得します。
        /// </summary>
        private static Dictionary<Vector2Int, int> FindReachable(IAiTrapNavigation board,
            Vector2Int origin, int maximumClimbHeight, out Dictionary<Vector2Int, Vector2Int> parents)
        {
            var queue = new Queue<Vector2Int>();
            var steps = new Dictionary<Vector2Int, int> { [origin] = 0 };
            parents = new Dictionary<Vector2Int, Vector2Int>();
            queue.Enqueue(origin);
            while (queue.Count > 0 && steps.Count < k_MaximumCoordinates)
            {
                Vector2Int current = queue.Dequeue();
                if (steps[current] >= k_MaximumSteps)
                {
                    continue;
                }

                foreach (Vector2Int neighbor in board.GetTrapNeighbors(current))
                {
                    if (steps.ContainsKey(neighbor) || !board.CanStep(current, neighbor, maximumClimbHeight))
                    {
                        continue;
                    }

                    steps.Add(neighbor, steps[current] + 1);
                    parents.Add(neighbor, current);
                    queue.Enqueue(neighbor);
                    if (steps.Count >= k_MaximumCoordinates)
                    {
                        break;
                    }
                }
            }

            return steps;
        }

        /// <summary>
        /// 観測した進行方向、味方の公開位置と到達可能な高台から予測先を選びます。
        /// </summary>
        private static (Vector2Int Forward, Vector2Int Approach, Vector2Int High) SelectGoals(
            IAiTrapNavigation board, Vector2Int origin, Vector2 direction, bool isMoving,
            IReadOnlyList<Vector2Int> allyCoordinates, Dictionary<Vector2Int, int> steps)
        {
            Vector3 start = board.GetWorldPosition(origin);
            Vector2Int forwardGoal = origin;
            Vector2Int highGoal = origin;
            Vector2Int approachGoal = origin;
            float forwardUtility = 0.0f;
            float highUtility = 0.0f;
            float nearestAlly = float.MaxValue;
            foreach (KeyValuePair<Vector2Int, int> candidate in steps)
            {
                Vector3 position = board.GetWorldPosition(candidate.Key);
                Vector3 offset = position - start;
                float forward = Vector2.Dot(new Vector2(offset.x, offset.z), direction);
                if (isMoving && forward > forwardUtility)
                {
                    forwardUtility = forward;
                    forwardGoal = candidate.Key;
                }

                float height = (board.GetFloor(candidate.Key) - board.GetFloor(origin)) * 4.0f - candidate.Value * 0.25f;
                if (height > highUtility)
                {
                    highUtility = height;
                    highGoal = candidate.Key;
                }

                if (allyCoordinates == null)
                {
                    continue;
                }

                foreach (Vector2Int ally in allyCoordinates)
                {
                    float distance = (position - board.GetWorldPosition(ally)).sqrMagnitude;
                    if (distance < nearestAlly)
                    {
                        nearestAlly = distance;
                        approachGoal = candidate.Key;
                    }
                }
            }

            return (forwardGoal, approachGoal, highGoal);
        }

        /// <summary>
        /// 同じ敵の経路が重なる地点は確率を重ねず、最大の確度と最短到着時刻を保持します。
        /// </summary>
        private static void AddRoute(IAiTrapNavigation board, Vector2Int origin, Vector2Int goal,
            Dictionary<Vector2Int, Vector2Int> parents, Dictionary<Vector2Int, int> steps,
            Dictionary<Vector2Int, AiTrapRouteSample> samples, float speed, float confidence, bool guardsHighGround)
        {
            var path = new List<Vector2Int>();
            Vector2Int current = goal;
            while (current != origin && parents.TryGetValue(current, out Vector2Int parent))
            {
                path.Add(current);
                current = parent;
            }

            path.Reverse();
            Vector2Int previous = origin;
            float elapsed = 0.0f;
            foreach (Vector2Int coordinate in path)
            {
                float edgeDistance = Vector3.Distance(board.GetWorldPosition(coordinate), board.GetWorldPosition(previous));
                elapsed += speed > 0.05f ? edgeDistance / speed : 1.0f;
                if (!samples.TryGetValue(coordinate, out AiTrapRouteSample sample))
                {
                    sample = new AiTrapRouteSample { Coordinate = coordinate, ArrivalSeconds = float.MaxValue };
                    samples.Add(coordinate, sample);
                }

                sample.Probability = Mathf.Max(sample.Probability, confidence / (1.0f + steps[coordinate] * 0.08f));
                sample.ArrivalSeconds = Mathf.Min(sample.ArrivalSeconds, elapsed);
                sample.GuardsHighGround |= guardsHighGround;
                previous = coordinate;
            }
        }
    }
}
