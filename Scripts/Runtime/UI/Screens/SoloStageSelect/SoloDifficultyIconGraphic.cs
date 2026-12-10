using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.AI.Solo;

namespace PranaTactics.UI.Screens.SoloStageSelect
{
    /// <summary>
    /// 六角形のバッジに難易度ごとのV字と、解放状態の鍵を描画します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SoloDifficultyIconGraphic : MaskableGraphic
    {
        /// <summary>
        /// 描画する難易度の図柄です。
        /// </summary>
        [SerializeField]
        private AiDifficulty _difficulty;

        /// <summary>
        /// 難易度の代わりに鍵を描画します。
        /// </summary>
        [SerializeField]
        private bool _isLock;

        /// <summary>
        /// 矩形に合わせた六角形バッジ、V字または鍵のメッシュを生成します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_isLock)
            {
                DrawPath(mesh, new[] { new Vector2(-0.22f, 0), new Vector2(-0.22f, 0.26f),
                    new Vector2(0, 0.38f), new Vector2(0.22f, 0.26f), new Vector2(0.22f, 0) });
                DrawPath(mesh, new[] { new Vector2(-0.35f, 0), new Vector2(0.35f, 0),
                    new Vector2(0.35f, -0.38f), new Vector2(-0.35f, -0.38f), new Vector2(-0.35f, 0) });
                DrawLine(mesh, new Vector2(0, -0.12f), new Vector2(0, -0.25f));
                return;
            }

            DrawBadge(mesh);
            int count = _difficulty switch
            {
                AiDifficulty.Easy => 1,
                AiDifficulty.Normal => 2,
                AiDifficulty.Hard => 3,
                AiDifficulty.Disaster => 4,
                _ => 3
            };
            for (int index = 0; index < count; index++)
            {
                float top = 0.06f + (count - 1) * 0.05f - index * 0.10f;
                DrawChevronArm(mesh, new Vector2(-0.25f, top), new Vector2(0.0f, top - 0.075f));
                DrawChevronArm(mesh, new Vector2(0.0f, top - 0.075f), new Vector2(0.25f, top));
            }
        }

        /// <summary>
        /// 金属の外枠、色付きの内枠と暗い内側を描画します。
        /// </summary>
        private void DrawBadge(VertexHelper mesh)
        {
            Color accent = color;
            DrawHexagonRing(mesh, 0.49f, 0.45f, true);
            for (int edge = 0; edge < 6; edge++)
            {
                Vector2 first = GetHexagonPoint(edge, 0.45f);
                Vector2 second = GetHexagonPoint(edge + 1, 0.45f);
                Color dark = new Color(accent.r * 0.055f + 0.015f, accent.g * 0.055f + 0.015f,
                    accent.b * 0.055f + 0.02f, accent.a);
                AddPolygon(mesh, new[] { Vector2.zero, first, second }, dark, false);
            }
            DrawHexagonRing(mesh, 0.435f, 0.398f, false, 0.12f);
            DrawHexagonRing(mesh, 0.424f, 0.409f, false);
        }

        /// <summary>
        /// 上下に頂点を持つ六角形の頂点を取得します。
        /// </summary>
        private static Vector2 GetHexagonPoint(int index, float radius)
        {
            float angle = (90.0f - index * 60.0f) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        /// <summary>
        /// 中央を塗りつぶさない六角形の帯を描画します。
        /// </summary>
        private void DrawHexagonRing(VertexHelper mesh, float outer, float inner, bool metallic, float opacity = 1.0f)
        {
            for (int edge = 0; edge < 6; edge++)
            {
                Vector2 outerFirst = GetHexagonPoint(edge, outer);
                Vector2 outerSecond = GetHexagonPoint(edge + 1, outer);
                Vector2 innerFirst = GetHexagonPoint(edge, inner);
                Vector2 innerSecond = GetHexagonPoint(edge + 1, inner);
                if (metallic)
                {
                    Vector2 first = outerFirst;
                    Vector2 second = outerSecond;
                    outerFirst = Vector2.Lerp(first, second, 0.055f);
                    outerSecond = Vector2.Lerp(first, second, 0.945f);
                    first = innerFirst;
                    second = innerSecond;
                    innerFirst = Vector2.Lerp(first, second, 0.055f);
                    innerSecond = Vector2.Lerp(first, second, 0.945f);
                }
                Color tint = metallic ? new Color(0.66f, 0.77f, 0.80f, color.a) : color;
                tint.a *= opacity;
                AddPolygon(mesh, new[] { outerFirst, outerSecond, innerSecond, innerFirst }, tint, true);
            }
        }

        /// <summary>
        /// V字の片側を描画し、Disasterでは全段共通の亀裂を切り抜きます。
        /// </summary>
        private void DrawChevronArm(VertexHelper mesh, Vector2 start, Vector2 end)
        {
            Vector2 thickness = new Vector2(0.0f, 0.045f);
            Vector2[] arm = { start, end, end - thickness, start - thickness };
            if (_difficulty != AiDifficulty.Disaster)
            {
                AddPolygon(mesh, arm, color, true);
                return;
            }

            Vector2[] crack =
            {
                new Vector2(-0.08f, 0.30f),
                new Vector2(-0.025f, 0.18f),
                new Vector2(-0.07f, 0.10f),
                new Vector2(0.035f, -0.015f),
                new Vector2(-0.005f, -0.10f),
                new Vector2(0.08f, -0.22f),
                new Vector2(0.045f, -0.30f)
            };
            for (int segment = 1; segment < crack.Length; segment++)
            {
                Vector2 upper = crack[segment - 1];
                Vector2 lower = crack[segment];
                float slope = (lower.x - upper.x) / (lower.y - upper.y);
                float intercept = upper.x - slope * upper.y;
                List<Vector2> band = ClipPolygon(arm, Vector2.down, upper.y);
                band = ClipPolygon(band, Vector2.up, -lower.y);
                List<Vector2> left = ClipPolygon(band, new Vector2(-1.0f, slope), intercept - 0.008f);
                List<Vector2> right = ClipPolygon(band, new Vector2(1.0f, -slope), -intercept - 0.008f);
                AddPolygon(mesh, left, color, true);
                AddPolygon(mesh, right, color, true);
            }
        }

        /// <summary>
        /// 凸多角形を直線の片側へ切り取り、亀裂を透明な隙間として表現します。
        /// </summary>
        private static List<Vector2> ClipPolygon(IReadOnlyList<Vector2> points, Vector2 normal, float offset)
        {
            var result = new List<Vector2>();
            if (points.Count == 0)
            {
                return result;
            }
            Vector2 previous = points[points.Count - 1];
            float previousDistance = Vector2.Dot(previous, normal) + offset;
            foreach (Vector2 current in points)
            {
                float currentDistance = Vector2.Dot(current, normal) + offset;
                if ((currentDistance >= 0.0f) != (previousDistance >= 0.0f))
                {
                    result.Add(Vector2.Lerp(previous, current, previousDistance / (previousDistance - currentDistance)));
                }
                if (currentDistance >= 0.0f)
                {
                    result.Add(current);
                }
                previous = current;
                previousDistance = currentDistance;
            }
            return result;
        }

        /// <summary>
        /// 正規化した凸多角形へ金属調の明暗を付けて描画します。
        /// </summary>
        private void AddPolygon(VertexHelper mesh, IReadOnlyList<Vector2> points, Color tint, bool shaded)
        {
            if (points.Count < 3)
            {
                return;
            }
            Rect rect = rectTransform.rect;
            float size = Mathf.Min(rect.width, rect.height);
            int offset = mesh.currentVertCount;
            foreach (Vector2 point in points)
            {
                float brightness = shaded ? Mathf.Lerp(0.65f, 1.15f, Mathf.InverseLerp(-0.49f, 0.49f, point.y)) : 1.0f;
                Color vertexColor = new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, tint.a);
                mesh.AddVert(rect.center + point * size, vertexColor, Vector2.zero);
            }
            for (int index = 1; index < points.Count - 1; index++)
            {
                mesh.AddTriangle(offset, offset + index, offset + index + 1);
            }
        }

        /// <summary>
        /// 順番に接続された線分を描画します。
        /// </summary>
        private void DrawPath(VertexHelper mesh, Vector2[] points)
        {
            for (int index = 1; index < points.Length; index++)
            {
                DrawLine(mesh, points[index - 1], points[index]);
            }
        }

        /// <summary>
        /// 正規化した2点から矩形内に太さ付きの線分を描画します。
        /// </summary>
        private void DrawLine(VertexHelper mesh, Vector2 start, Vector2 end)
        {
            Rect rect = rectTransform.rect;
            float size = Mathf.Min(rect.width, rect.height);
            if (size <= 0.0f)
            {
                return;
            }

            Vector2 first = rect.center + start * size;
            Vector2 second = rect.center + end * size;
            Vector2 direction = (second - first).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * size * 0.028f;
            int offset = mesh.currentVertCount;
            mesh.AddVert(first - normal, color, Vector2.zero);
            mesh.AddVert(first + normal, color, Vector2.zero);
            mesh.AddVert(second + normal, color, Vector2.zero);
            mesh.AddVert(second - normal, color, Vector2.zero);
            mesh.AddTriangle(offset, offset + 1, offset + 2);
            mesh.AddTriangle(offset, offset + 2, offset + 3);
        }
    }
}
