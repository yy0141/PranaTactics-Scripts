using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// ロビーのカードに、人物の比率を保って上寄りに切り抜いた絵を描画します。
    /// </summary>
    public sealed class LobbyPortraitImage : Image
    {
        /// <summary>
        /// 顔をカード上部に残すため、縦のトリミングを画像の下側へ寄せます。
        /// </summary>
        private const float k_TopCropAlignment = 0.88f;

        /// <summary>
        /// 準備済みの動画フレームです。存在しない間は元の静止画を使用します。
        /// </summary>
        private Texture _videoTexture;

        public override Texture mainTexture => _videoTexture != null ? _videoTexture : base.mainTexture;

        /// <summary>
        /// 動画の準備完了時だけ描画先を切り替え、カードの形状とレイアウトを維持します。
        /// </summary>
        internal void SetVideoTexture(Texture texture)
        {
            if (_videoTexture == texture)
            {
                return;
            }

            _videoTexture = texture;
            SetVerticesDirty();
            SetMaterialDirty();
        }

        /// <summary>
        /// カードの輪郭を、左下から反時計回りに取得します。
        /// </summary>
        internal static Vector2[] CreateOutline(Rect rect)
        {
            float bevel = Mathf.Min(39.0f, Mathf.Min(rect.width, rect.height) * 0.2f);
            float corner = bevel * 0.28f;
            return new[]
            {
                new Vector2(rect.xMin + corner, rect.yMin),
                new Vector2(rect.xMax - bevel, rect.yMin),
                new Vector2(rect.xMax, rect.yMin + bevel),
                new Vector2(rect.xMax, rect.yMax - corner),
                new Vector2(rect.xMax - corner, rect.yMax),
                new Vector2(rect.xMin + bevel, rect.yMax),
                new Vector2(rect.xMin, rect.yMax - bevel),
                new Vector2(rect.xMin, rect.yMin + corner)
            };
        }

        /// <summary>
        /// トリミングした画像を、角を落としたカードの輪郭内へ収めます。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            Sprite portrait = overrideSprite != null ? overrideSprite : sprite;
            Rect rect = GetPixelAdjustedRect();
            bool hasVideo = _videoTexture != null;
            if ((!hasVideo && portrait == null) || rect.width <= 0.0f || rect.height <= 0.0f)
            {
                return;
            }

            Vector4 bounds = hasVideo ? new Vector4(0.0f, 0.0f, 1.0f, 1.0f) : DataUtility.GetOuterUV(portrait);
            float aspect = rect.width / rect.height;
            float sourceAspect = hasVideo ? (float)_videoTexture.width / _videoTexture.height :
                portrait.rect.width / portrait.rect.height;
            float width = Mathf.Min(1.0f, aspect / sourceAspect);
            float height = Mathf.Min(1.0f, sourceAspect / aspect);
            foreach (Vector2 position in CreateOutline(rect))
            {
                float x = (1.0f - width) * 0.5f + (position.x - rect.xMin) / rect.width * width;
                float y = (1.0f - height) * k_TopCropAlignment + (position.y - rect.yMin) / rect.height * height;
                Vector2 uv = new(Mathf.Lerp(bounds.x, bounds.z, x), Mathf.Lerp(bounds.y, bounds.w, y));
                vertices.AddVert(position, color, uv);
            }

            for (int index = 1; index < vertices.currentVertCount - 1; index++)
            {
                vertices.AddTriangle(0, index, index + 1);
            }
        }

        /// <summary>
        /// 動画表示中は、元のスプライトに付随する分離アルファを使用しません。
        /// </summary>
        protected override void UpdateMaterial()
        {
            base.UpdateMaterial();
            if (_videoTexture != null)
            {
                canvasRenderer.SetAlphaTexture(null);
            }
        }
    }
}
