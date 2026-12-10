using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// ソロロビー専用のカード枠、情報パネルとロールアイコンを表示します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyPortraitFrame : MaskableGraphic
    {
        /// <summary>
        /// 対象メンバーのロールを表示する画像です。
        /// </summary>
        [SerializeField]
        private Image _roleIcon;

        /// <summary>
        /// 編成を切り替えたときに現在のロールを反映します。
        /// </summary>
        internal void SetRoleIcon(Sprite icon)
        {
            if (_roleIcon != null)
            {
                _roleIcon.sprite = icon;
                _roleIcon.enabled = icon != null;
            }
        }

        /// <summary>
        /// 半透明の名前帯と、斜めに切り欠いた発光枠を描画します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            Rect rect = GetPixelAdjustedRect();
            if (rect.width <= 0.0f || rect.height <= 0.0f)
            {
                return;
            }

            Vector2[] outline = LobbyPortraitImage.CreateOutline(rect);
            AddFooter(vertices, rect, outline);
            AddFrameBand(vertices, Expand(rect, 11.0f), rect, Tint(color, 0.0f), Tint(color, 0.20f));
            AddFrameBand(vertices, rect, Expand(rect, -10.0f), Tint(color, 0.34f), Tint(color, 0.0f));
            Color rim = Tint(Color.Lerp(color, Color.white, 0.48f), 1.0f);
            AddFrameBand(vertices, rect, Expand(rect, -2.0f), rim, rim);
            AddCornerAccent(vertices, outline[5], outline[6]);
            AddCornerAccent(vertices, outline[1], outline[2]);
        }

        /// <summary>
        /// カード下部に、絵を透かして文字を読みやすくする情報帯を追加します。
        /// </summary>
        private void AddFooter(VertexHelper vertices, Rect rect, Vector2[] outline)
        {
            float top = rect.yMin + rect.height * 0.208f;
            Vector2[] points =
            {
                outline[0], outline[1], outline[2],
                new Vector2(rect.xMax, top),
                new Vector2(rect.xMin + 49.0f, top),
                new Vector2(rect.xMin, top - 49.0f), outline[7]
            };
            Color lower = Color.Lerp(new Color(0.025f, 0.043f, 0.077f), color, 0.14f);
            Color upper = new(0.028f, 0.048f, 0.082f);
            foreach (Vector2 point in points)
            {
                float height = Mathf.InverseLerp(rect.yMin, top, point.y);
                AddVertex(vertices, point, Color.Lerp(Tint(lower, 0.98f), Tint(upper, 0.83f), height));
            }

            for (int index = 1; index < points.Length - 1; index++)
            {
                vertices.AddTriangle(0, index, index + 1);
            }

            AddStroke(vertices, points[4], points[3], 1.25f, Tint(color, 0.54f));
            AddStroke(vertices, points[5], points[4], 2.0f, Tint(Color.Lerp(color, Color.white, 0.55f), 0.88f));
        }

        /// <summary>
        /// 角を落とした2本の輪郭の間に、枠線または発光の帯を追加します。
        /// </summary>
        private static void AddFrameBand(VertexHelper vertices, Rect outer, Rect inner, Color outerColor, Color innerColor)
        {
            Vector2[] outerPoints = LobbyPortraitImage.CreateOutline(outer);
            Vector2[] innerPoints = LobbyPortraitImage.CreateOutline(inner);
            for (int index = 0; index < outerPoints.Length; index++)
            {
                int next = (index + 1) % outerPoints.Length;
                int start = vertices.currentVertCount;
                AddVertex(vertices, outerPoints[index], outerColor);
                AddVertex(vertices, outerPoints[next], outerColor);
                AddVertex(vertices, innerPoints[next], innerColor);
                AddVertex(vertices, innerPoints[index], innerColor);
                vertices.AddTriangle(start, start + 1, start + 2);
                vertices.AddTriangle(start, start + 2, start + 3);
            }
        }

        /// <summary>
        /// 切り欠いた角の内側へ、短い発光ラインを追加します。
        /// </summary>
        private void AddCornerAccent(VertexHelper vertices, Vector2 from, Vector2 to)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 inward = new Vector2(-direction.y, direction.x) * 8.0f;
            AddStroke(vertices, from + direction * 6.0f + inward, to - direction * 6.0f + inward, 4.0f, color);
        }

        /// <summary>
        /// 2点間に指定幅の線を追加します。
        /// </summary>
        private static void AddStroke(VertexHelper vertices, Vector2 from, Vector2 to, float width, Color tint)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * width * 0.5f;
            int start = vertices.currentVertCount;
            AddVertex(vertices, from - normal, tint);
            AddVertex(vertices, to - normal, tint);
            AddVertex(vertices, to + normal, tint);
            AddVertex(vertices, from + normal, tint);
            vertices.AddTriangle(start, start + 1, start + 2);
            vertices.AddTriangle(start, start + 2, start + 3);
        }

        /// <summary>
        /// グラフィックの色を保ったまま透明度を設定します。
        /// </summary>
        private Color Tint(Color tint, float alpha)
        {
            tint.a = color.a * alpha;
            return tint;
        }

        /// <summary>
        /// カードの中心を固定して矩形の四辺を広げます。
        /// </summary>
        private static Rect Expand(Rect rect, float amount)
        {
            return Rect.MinMaxRect(rect.xMin - amount, rect.yMin - amount, rect.xMax + amount, rect.yMax + amount);
        }

        /// <summary>
        /// テクスチャを使わない装飾の頂点を追加します。
        /// </summary>
        private static void AddVertex(VertexHelper vertices, Vector2 position, Color tint)
        {
            vertices.AddVert(position, tint, Vector2.zero);
        }
    }
}
