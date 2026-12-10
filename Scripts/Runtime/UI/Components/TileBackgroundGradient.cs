using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    /// <summary>
    /// キャラタイルの背景Imageだけに、指定色と方向のグラデーションを適用します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public sealed class TileBackgroundGradient : BaseMeshEffect
    {
        /// <summary>
        /// 終点の色と、左から右を0度とする時計回りの角度です。
        /// </summary>
        private Color _endColor;
        private float _angle;

        /// <summary>
        /// 背景の始点色、終点色と方向を設定します。
        /// </summary>
        /// <param name="angle">
        /// 0度で左から右、90度で上から下です。
        /// </param>
        public void SetGradient(Color startColor, Color endColor, float angle)
        {
            angle = float.IsNaN(angle) || float.IsInfinity(angle) ? 90.0f : Mathf.Repeat(angle, 360.0f);
            if (graphic.color == startColor && _endColor == endColor && _angle == angle)
            {
                return;
            }

            graphic.color = startColor;
            _endColor = endColor;
            _angle = angle;
            graphic.SetVerticesDirty();
        }

        /// <summary>
        /// 背景の頂点位置に応じて色と透明度を補間します。
        /// </summary>
        public override void ModifyMesh(VertexHelper vertexHelper)
        {
            if (!IsActive())
            {
                return;
            }

            Rect rect = graphic.rectTransform.rect;
            float radians = _angle * Mathf.Deg2Rad;
            float directionX = Mathf.Cos(radians);
            float directionY = -Mathf.Sin(radians);
            float projectionWidth = Mathf.Abs(directionX) * rect.width + Mathf.Abs(directionY) * rect.height;
            if (projectionWidth <= 0.0f)
            {
                return;
            }

            UIVertex vertex = default;
            for (int index = 0; index < vertexHelper.currentVertCount; index++)
            {
                vertexHelper.PopulateUIVertex(ref vertex, index);
                float projection = (vertex.position.x - rect.center.x) * directionX
                    + (vertex.position.y - rect.center.y) * directionY;
                float amount = Mathf.Clamp01(0.5f + projection / projectionWidth);
                vertex.color = Color.Lerp(graphic.color, _endColor, amount);
                vertexHelper.SetUIVertex(vertex, index);
            }
        }
    }
}
