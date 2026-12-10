using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    /// <summary>
    /// 左上角の上辺と左辺に沿う直角二等辺三角形を描画します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CornerTriangleGraphic : MaskableGraphic
    {
        /// <summary>
        /// 描画領域の左上角から、水平辺と垂直辺を同じ長さで構築します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            Rect rect = rectTransform.rect;
            float side = Mathf.Min(rect.width, rect.height);
            if (side <= 0.0f)
            {
                return;
            }

            Vector2 corner = new(rect.xMin, rect.yMax);
            vertexHelper.AddVert(corner, color, Vector2.zero);
            vertexHelper.AddVert(corner + Vector2.right * side, color, Vector2.zero);
            vertexHelper.AddVert(corner + Vector2.down * side, color, Vector2.zero);
            vertexHelper.AddTriangle(0, 1, 2);
        }
    }
}
