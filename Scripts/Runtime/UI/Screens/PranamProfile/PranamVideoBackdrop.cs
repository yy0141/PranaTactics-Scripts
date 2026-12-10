using System;
using UnityEngine;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 拡大前の画面をGPU上に保持し、背景用の分離ガウシアンぼかしを適用します。
    /// </summary>
    internal sealed class PranamVideoBackdrop : IDisposable
    {
        /// <summary>
        /// ぼかし方向と画素単位の広がりを指定するプロパティです。
        /// </summary>
        private static readonly int s_blurDirection = Shader.PropertyToID("_BlurDirection");

        /// <summary>
        /// 背景だけに使用する実行時マテリアルです。
        /// </summary>
        private readonly Material _material;

        /// <summary>
        /// スクリーンショットとして取得した拡大前の画面です。
        /// </summary>
        private readonly Texture2D _capture;

        /// <summary>
        /// 水平方向のぼかし結果です。
        /// </summary>
        private readonly RenderTexture _horizontal;

        /// <summary>
        /// 二方向のぼかし結果です。
        /// </summary>
        private readonly RenderTexture _blurred;

        /// <summary>
        /// 描画完了後の画面を取得します。
        /// </summary>
        /// <remarks>
        /// 呼び出し側はWaitForEndOfFrameの後で生成します。
        /// RenderTextureへの直接キャプチャで生じる上下方向の差を避けるため、
        /// 背景は拡大開始時に一度だけTexture2Dとして取得します。
        /// </remarks>
        public PranamVideoBackdrop(Shader shader)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                _material = new Material(shader);
                _capture = CaptureBackground();

                _capture.filterMode = FilterMode.Bilinear;
                _capture.wrapMode = TextureWrapMode.Clamp;
                _horizontal = CreateTexture(Mathf.Max(1, _capture.width / 2), Mathf.Max(1, _capture.height / 2));
                _blurred = CreateTexture(_horizontal.width, _horizontal.height);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        /// <summary>
        /// 指定された半径で画面をぼかし、表示するテクスチャを返します。
        /// </summary>
        /// <param name="radius">
        /// 画面の画素を基準とするぼかしの広がりです。0で無効になります。
        /// </param>
        public Texture Apply(float radius)
        {
            if (radius <= 0.0f)
            {
                return _capture;
            }

            RenderTexture previous = RenderTexture.active;
            bool previousSrgbWrite = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = false;
                _material.SetVector(s_blurDirection, new Vector4(radius / _capture.width, 0.0f, 0.0f, 0.0f));
                Graphics.Blit(_capture, _horizontal, _material);
                _material.SetVector(s_blurDirection, new Vector4(0.0f, radius / _capture.height, 0.0f, 0.0f));
                Graphics.Blit(_horizontal, _blurred, _material);
                return _blurred;
            }
            finally
            {
                GL.sRGBWrite = previousSrgbWrite;
                RenderTexture.active = previous;
            }
        }

        /// <summary>
        /// スクリーンショットの画素値を維持し、表示用のsRGBテクスチャとして取得します。
        /// </summary>
        /// <remarks>
        /// Linear色空間では、sRGBの画素値を持つキャプチャがLinear形式で返される場合に、
        /// 生データをsRGB形式へ移します。画素への追加のガンマ変換は行いません。
        /// </remarks>
        private static Texture2D CaptureBackground()
        {
            Texture2D screenshot = ScreenCapture.CaptureScreenshotAsTexture();
            if (screenshot == null)
            {
                throw new InvalidOperationException("兵装動画の拡大背景を取得できませんでした。");
            }

            if (QualitySettings.activeColorSpace != ColorSpace.Linear || screenshot.isDataSRGB)
            {
                return screenshot;
            }

            Texture2D srgbCapture = null;
            try
            {
                srgbCapture = new Texture2D(screenshot.width, screenshot.height, screenshot.format, false, false);
                srgbCapture.LoadRawTextureData(screenshot.GetRawTextureData<byte>());
                srgbCapture.Apply(false, true);
                return srgbCapture;
            }
            catch
            {
                UnityEngine.Object.Destroy(srgbCapture);
                throw;
            }
            finally
            {
                UnityEngine.Object.Destroy(screenshot);
            }
        }

        /// <summary>
        /// ぼかし途中のLinear値を色変換せず保持する描画先を生成します。
        /// </summary>
        private static RenderTexture CreateTexture(int width, int height)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            return texture;
        }

        /// <summary>
        /// 拡大表示専用のGPUリソースを解放します。
        /// </summary>
        public void Dispose()
        {
            UnityEngine.Object.Destroy(_capture);
            ReleaseTexture(_horizontal);
            ReleaseTexture(_blurred);
            UnityEngine.Object.Destroy(_material);
        }

        /// <summary>
        /// 描画先とUnityオブジェクトを解放します。
        /// </summary>
        private static void ReleaseTexture(RenderTexture texture)
        {
            if (texture == null)
            {
                return;
            }

            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }
}
