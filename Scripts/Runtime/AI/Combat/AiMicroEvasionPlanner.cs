using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.AI.Solo
{
    /// <summary>
    /// 自身が観測した攻撃予測または発動予兆のある罠の危険領域です。
    /// </summary>
    internal sealed class AiEvasionThreat
    {
        public Vector3 Position { get; set; }
        public float Radius { get; set; }
    }

    /// <summary>
    /// 計画済みの移動経路で危険から離れられるかを判定します。
    /// </summary>
    internal static class AiMicroEvasionPlanner
    {
        /// <summary>
        /// マクロで計画済みの次の一歩で危険から離れられるかを判定します。
        /// </summary>
        internal static bool IsSaferStep(Vector3 origin, Vector3 destination, IReadOnlyList<AiEvasionThreat> threats)
        {
            float currentDanger = EvaluateDanger(origin, threats);
            return currentDanger > 0.0f && EvaluateDanger(destination, threats) < currentDanger - 1.0f;
        }

        /// <summary>
        /// 予測命中位置と罠の周囲へ近づくほど危険度を高くします。
        /// </summary>
        private static float EvaluateDanger(Vector3 position, IReadOnlyList<AiEvasionThreat> threats)
        {
            float danger = 0.0f;
            foreach (AiEvasionThreat threat in threats)
            {
                if (threat == null || !(threat.Radius > 0.0f) || float.IsInfinity(threat.Radius))
                {
                    continue;
                }
                float x = position.x - threat.Position.x;
                float z = position.z - threat.Position.z;
                float distance = Mathf.Sqrt(x * x + z * z);
                danger += Mathf.Max(0.0f, 1.0f - distance / threat.Radius) * 100.0f;
            }
            return danger;
        }
    }
}
