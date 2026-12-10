using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 罠本体と独立したVFX Graphで、予兆、地表パルスと細い電流枝を再生します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StealthBreakTrapEffectController : MonoBehaviour
    {
        private StealthBreakEffectProfile _profile;
        private VisualEffect _graph;
        private Material _material;
        private RenderTexture _texture;
        private float _startedAt;
        private float _radius;
        private float _seed;

        /// <summary>
        /// 元の罠が破棄されても継続するパルスを同じシーンに生成します。
        /// </summary>
        public static StealthBreakTrapEffectController PlayTrapActivateEffect(
            Vector3 origin, float radius, StealthBreakEffectProfile profile, Scene scene)
        {
            if (profile == null || profile.PulseGraph == null || profile.PulseMaterial == null ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0.0f)
            {
                Debug.LogError("ジャミングパルスのVFX設定または半径が不正です。");
                return null;
            }

            var root = new GameObject("Stealth Break Pulse");
            SceneManager.MoveGameObjectToScene(root, scene);
            int layer = LayerMask.NameToLayer("Trigger");
            root.layer = layer >= 0 ? layer : 0;
            root.transform.SetPositionAndRotation(origin + Vector3.up * profile.GroundOffset,
                Quaternion.Euler(90.0f, 0.0f, 0.0f));
            StealthBreakTrapEffectController effect = root.AddComponent<StealthBreakTrapEffectController>();
            effect._profile = profile;
            effect._radius = radius;
            effect._startedAt = Time.time;
            effect._seed = Random.Range(0.0f, 4096.0f);
            effect._material = new Material(profile.PulseMaterial);
            effect._texture = new RenderTexture(profile.TextureResolution, profile.TextureResolution,
                0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "Jamming Pulse Texture",
                wrapMode = TextureWrapMode.Clamp
            };
            if (!effect._texture.Create())
            {
                Debug.LogError("ジャミングパルスの描画領域を確保できません。");
                Destroy(root);
                return null;
            }

            effect._graph = root.AddComponent<VisualEffect>();
            effect._graph.visualEffectAsset = profile.PulseGraph;
            if (!effect._graph.HasTexture("EffectTexture"))
            {
                Debug.LogError("パルスGraphにEffectTextureがありません。");
                Destroy(root);
                return null;
            }
            effect._graph.SetTexture("EffectTexture", effect._texture);
            effect.RenderAtTime(0.0f);
            effect._graph.Reinit();
            return effect;
        }

        /// <summary>
        /// ゲーム時間でパルスを進め、終了時に描画資源を解放します。
        /// </summary>
        private void Update()
        {
            if (!RenderAtTime(Time.time - _startedAt))
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// 指定した経過時間の予兆、リングと短命な電流枝をGPUで合成します。
        /// </summary>
        public bool RenderAtTime(float elapsed)
        {
            if (_material == null || _texture == null || _profile == null)
            {
                return false;
            }
            float canvas = (_radius + _profile.BranchLength + _profile.RingWidth) * 2.1f;
            transform.localScale = Vector3.one * canvas;
            _material.SetFloat("_CanvasSize", canvas);
            _material.SetFloat("_Radius", _radius);
            _material.SetFloat("_Elapsed", Mathf.Max(0.0f, elapsed));
            _material.SetVector("_Timing", new Vector4(_profile.ChargeDuration,
                _profile.ExpansionDuration, _profile.FadeDuration, _seed));
            _material.SetVector("_Ring", new Vector4(_profile.RingWidth,
                _profile.RingOpacity, _profile.NoiseIntensity, _profile.BranchCount));
            _material.SetVector("_Branch", new Vector4(_profile.BranchLength,
                _profile.BranchWidth, _profile.BranchLifetime, 0.0f));
            _material.SetColor("_MainColor", _profile.MainColor);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(null, _texture, _material);
            }
            finally
            {
                RenderTexture.active = previous;
            }
            if (!Application.isPlaying && _graph != null)
            {
                _graph.Simulate(1.0f / 60.0f, 1);
            }
            return elapsed < _profile.Lifetime;
        }

        /// <summary>
        /// シーン終了や途中キャンセルでも所有するGPU資源を解放します。
        /// </summary>
        private void OnDestroy()
        {
            if (_texture != null)
            {
                _texture.Release();
            }
            Release(_texture);
            Release(_material);
        }

        /// <summary>
        /// 実行環境に合わせて所有アセットだけを破棄します。
        /// </summary>
        private static void Release(Object resource)
        {
            if (resource == null)
            {
                return;
            }
            if (Application.isPlaying)
            {
                Destroy(resource);
            }
            else
            {
                DestroyImmediate(resource);
            }
        }
    }
}
