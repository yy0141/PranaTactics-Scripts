using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    /// <summary>
    /// 全ロールを表す、丸を3行3列に並べたアイコンを描画します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class NineDotIconGraphic : MaskableGraphic
    {
        /// <summary>
        /// 丸の輪郭を構成する分割数です。
        /// </summary>
        private const int k_CircleSegments = 24;

        /// <summary>
        /// 矩形の中央へ、同じ大きさの丸を等間隔に配置します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            Rect rect = rectTransform.rect;
            float size = Mathf.Min(rect.width, rect.height);
            if (size <= 0)
            {
                return;
            }

            float spacing = size * 0.27f;
            float radius = size * 0.075f;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    Vector2 center = rect.center + new Vector2(column - 1, row - 1) * spacing;
                    int start = vertexHelper.currentVertCount;
                    vertexHelper.AddVert(center, color, Vector2.zero);
                    for (int segment = 0; segment < k_CircleSegments; segment++)
                    {
                        float angle = segment * Mathf.PI * 2.0f / k_CircleSegments;
                        Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                        vertexHelper.AddVert(point, color, Vector2.zero);
                    }

                    for (int segment = 0; segment < k_CircleSegments; segment++)
                    {
                        vertexHelper.AddTriangle(start, start + 1 + segment,
                            start + 1 + (segment + 1) % k_CircleSegments);
                    }
                }
            }
        }
    }
}
