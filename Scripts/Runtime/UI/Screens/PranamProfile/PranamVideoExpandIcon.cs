using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 動画の右下に表示する拡大・縮小アイコンを描画します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamVideoExpandIcon : MaskableGraphic
    {
        /// <summary>
        /// 内向きの縮小アイコンを表示するかどうかです。
        /// </summary>
        private bool _isExpanded;

        /// <summary>
        /// 拡大状態に合わせて四隅の向きを更新します。
        /// </summary>
        public void SetExpanded(bool isExpanded)
        {
            if (_isExpanded == isExpanded)
            {
                return;
            }

            _isExpanded = isExpanded;
            SetVerticesDirty();
        }

        /// <summary>
        /// 半透明の背景と、四隅を示す白い線を描画します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            Rect rect = rectTransform.rect;
            AddRectangle(helper, rect, new Color(0.015f, 0.025f, 0.035f, 0.8f));
            Vector2 center = rect.center;
            float extent = Mathf.Min(rect.width, rect.height) * 0.24f;
            float length = extent * 0.75f;
            const float k_Thickness = 2.0f;

            for (int horizontal = -1; horizontal <= 1; horizontal += 2)
            {
                for (int vertical = -1; vertical <= 1; vertical += 2)
                {
                    Vector2 corner = center + new Vector2(horizontal * extent, vertical * extent);
                    if (_isExpanded)
                    {
                        corner -= new Vector2(horizontal * length, vertical * length);
                    }

                    float direction = _isExpanded ? 1.0f : -1.0f;
                    Vector2 horizontalEnd = corner + new Vector2(horizontal * direction * length, 0.0f);
                    Vector2 verticalEnd = corner + new Vector2(0.0f, vertical * direction * length);
                    AddRectangle(helper, Rect.MinMaxRect(
                        Mathf.Min(corner.x, horizontalEnd.x) - k_Thickness * 0.5f,
                        corner.y - k_Thickness * 0.5f,
                        Mathf.Max(corner.x, horizontalEnd.x) + k_Thickness * 0.5f,
                        corner.y + k_Thickness * 0.5f), color);
                    AddRectangle(helper, Rect.MinMaxRect(
                        corner.x - k_Thickness * 0.5f,
                        Mathf.Min(corner.y, verticalEnd.y) - k_Thickness * 0.5f,
                        corner.x + k_Thickness * 0.5f,
                        Mathf.Max(corner.y, verticalEnd.y) + k_Thickness * 0.5f), color);
                }
            }
        }

        /// <summary>
        /// 指定色の四角形をメッシュへ追加します。
        /// </summary>
        private static void AddRectangle(VertexHelper helper, Rect rect, Color tint)
        {
            int first = helper.currentVertCount;
            helper.AddVert(new Vector3(rect.xMin, rect.yMin), tint, Vector2.zero);
            helper.AddVert(new Vector3(rect.xMin, rect.yMax), tint, Vector2.zero);
            helper.AddVert(new Vector3(rect.xMax, rect.yMax), tint, Vector2.zero);
            helper.AddVert(new Vector3(rect.xMax, rect.yMin), tint, Vector2.zero);
            helper.AddTriangle(first, first + 1, first + 2);
            helper.AddTriangle(first, first + 2, first + 3);
        }
    }
}
