using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    /// <summary>
    /// 背景を塗りつぶさず、タイルの四辺だけを描画します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TileBorderGraphic : MaskableGraphic
    {
        /// <summary>
        /// ローカル座標における横方向と縦方向の枠線の太さです。
        /// </summary>
        private Vector2 _thickness = Vector2.one;

        public Vector2 Thickness
        {
            get => _thickness;
            set
            {
                Vector2 safeValue = new(SanitizeThickness(value.x), SanitizeThickness(value.y));
                if (_thickness == safeValue)
                {
                    return;
                }

                _thickness = safeValue;
                SetVerticesDirty();
            }
        }

        /// <summary>
        /// 背景Imageとは独立した、親全体を囲む枠線を作成します。
        /// </summary>
        public static TileBorderGraphic Create(Transform parent)
        {
            Outline previousOutline = parent.GetComponent<Outline>();
            if (previousOutline != null)
            {
                previousOutline.enabled = false;
            }

            TileBorderGraphic existing = parent.GetComponentInChildren<TileBorderGraphic>(true);
            if (existing != null)
            {
                existing.EnsureCanvasRenderer();
                return existing;
            }

            var borderObject = new GameObject("Tile Border", typeof(RectTransform), typeof(CanvasRenderer));
            borderObject.layer = parent.gameObject.layer;
            RectTransform rect = borderObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            TileBorderGraphic border = borderObject.AddComponent<TileBorderGraphic>();
            border.raycastTarget = false;
            return border;
        }

        /// <summary>
        /// 旧プレビューで生成された枠線も、クリッピング登録前に描画依存を補完します。
        /// </summary>
        protected override void OnEnable()
        {
            EnsureCanvasRenderer();
            base.OnEnable();
        }

        /// <summary>
        /// マスクと描画処理に必要なCanvasRendererを取得可能にします。
        /// </summary>
        private void EnsureCanvasRenderer()
        {
            if (GetComponent<CanvasRenderer>() == null)
            {
                gameObject.AddComponent<CanvasRenderer>();
            }
        }

        /// <summary>
        /// 中央に三角形を置かず、重なりのない四本の帯を生成します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            Rect rect = rectTransform.rect;
            float horizontal = Mathf.Min(_thickness.x, rect.width * 0.499f);
            float vertical = Mathf.Min(_thickness.y, rect.height * 0.499f);
            if (horizontal <= 0 || vertical <= 0 || rect.width <= 0 || rect.height <= 0)
            {
                return;
            }

            AddStrip(vertexHelper, rect.xMin, rect.yMin, rect.xMax, rect.yMin + vertical);
            AddStrip(vertexHelper, rect.xMin, rect.yMax - vertical, rect.xMax, rect.yMax);
            AddStrip(vertexHelper, rect.xMin, rect.yMin + vertical, rect.xMin + horizontal, rect.yMax - vertical);
            AddStrip(vertexHelper, rect.xMax - horizontal, rect.yMin + vertical, rect.xMax, rect.yMax - vertical);
        }

        /// <summary>
        /// 一本の枠線に相当する矩形だけを追加します。
        /// </summary>
        private void AddStrip(VertexHelper vertexHelper, float left, float bottom, float right, float top)
        {
            int start = vertexHelper.currentVertCount;
            vertexHelper.AddVert(new Vector3(left, bottom), color, Vector2.zero);
            vertexHelper.AddVert(new Vector3(left, top), color, Vector2.zero);
            vertexHelper.AddVert(new Vector3(right, top), color, Vector2.zero);
            vertexHelper.AddVert(new Vector3(right, bottom), color, Vector2.zero);
            vertexHelper.AddTriangle(start, start + 1, start + 2);
            vertexHelper.AddTriangle(start, start + 2, start + 3);
        }

        /// <summary>
        /// 不正な値や負の太さを描画に使用しません。
        /// </summary>
        private static float SanitizeThickness(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0 : Mathf.Max(0, value);
        }
    }
}
