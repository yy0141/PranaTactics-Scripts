#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 罠への進入と加速の実演に使用する直線経路を計算します。
    /// </summary>
    internal static class PranamCapturePath
    {
        /// <summary>
        /// 加速終了後の硬直と通常移動への復帰も撮影できる、平地の直線経路を作成します。
        /// </summary>
        public static List<Vector2Int> CreateAccelerationCourse(Vector2Int start)
        {
            var path = new List<Vector2Int>();
            for (int step = 1; step <= 8; step++)
            {
                path.Add(new Vector2Int(start.x, start.y - step * 2));
            }
            return path;
        }

        /// <summary>
        /// 全罠で検知範囲までの距離を揃え、停止する罠は設置マスの中央を終点にします。
        /// </summary>
        public static List<Vector2Int> Create(Vector2Int center, int triggerRange, bool stopOnEntry)
        {
            if (triggerRange < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(triggerRange));
            }

            var path = new List<Vector2Int>();
            int first = center.y - (triggerRange + 2) * 2;
            int last = stopOnEntry ? center.y : center.y + (triggerRange + 2) * 2;
            for (int y = first; y <= last; y += 2)
            {
                path.Add(new Vector2Int(center.x, y));
            }

            return path;
        }
    }
}
#endif
