using UnityEngine;

using PranaTactics.Board;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 現在のセルの描画上面を基準に、罠VFXの接地点を解決します。
    /// </summary>
    public static class TrapEffectSurface
    {
        /// <summary>
        /// 入力位置をセル上面へ投影し、Colliderが低い場合も描画面より下げません。
        /// </summary>
        public static Vector3 Resolve(HexCell cell, Vector3 position, out Vector3 normal)
        {
            normal = Vector3.up;
            if (cell == null || !cell.TryGetSurfacePosition(out Vector3 surface))
            {
                return position;
            }
            normal = cell.transform.up;
            position -= normal * Vector3.Dot(position - surface, normal);
            if (cell.TryGetComponent(out Collider ground))
            {
                float distance = Mathf.Max(2.0f, ground.bounds.size.magnitude + 1.0f);
                if (ground.Raycast(new Ray(position + normal * distance, -normal), out RaycastHit hit, distance * 2.0f) &&
                    Vector3.Dot(hit.point - position, normal) >= 0.0f)
                {
                    position = hit.point;
                    normal = hit.normal;
                }
            }
            return position;
        }
    }
}
