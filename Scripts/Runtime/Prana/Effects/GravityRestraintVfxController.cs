using UnityEngine;
using UnityEngine.VFX;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 重力リング、疎な円柱とGPU粒子の形成、維持、解除を制御します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityRestraintVfxController : MonoBehaviour
    {
        [SerializeField]
        private MeshRenderer _groundRing;
        [SerializeField]
        private MeshRenderer _fieldColumn;
        [SerializeField]
        private VisualEffect _particles;
        [SerializeField]
        private VisualEffect _release;
        private GravityRestraintEffectProfile _profile;
        private GravityRestraintEffectManager _owner;
        private MaterialPropertyBlock _properties;
        private float _startedAt;
        private float _radius;
        private float _releasedAt = -1.0f;
        private bool _activationOnly;
        private bool _isVisible = true;

        public bool IsReleasing => _releasedAt >= 0.0f;
        public int LeaseVersion { get; private set; }

        /// <summary>
        /// 描画用プロパティを一度だけ確保します。
        /// </summary>
        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
        }

        /// <summary>
        /// 返却先のシーンプールを設定します。
        /// </summary>
        public void SetOwner(GravityRestraintEffectManager owner)
        {
            _owner = owner;
        }

        /// <summary>
        /// 前回の粒子と解除状態をリセットして形成を開始します。
        /// </summary>
        public void PlayBind(GravityRestraintEffectProfile profile, bool activationOnly, float radius)
        {
            if (_properties == null)
            {
                _properties = new MaterialPropertyBlock();
            }
            _profile = profile;
            _radius = radius;
            LeaseVersion++;
            _startedAt = Time.time;
            _releasedAt = -1.0f;
            _activationOnly = activationOnly;
            _isVisible = true;
            transform.localScale = Vector3.one;
            SetEffectRadius(radius);
            foreach (VisualEffect graph in new[] { _particles, _release })
            {
                if (graph == null)
                {
                    continue;
                }
                graph.Reinit();
                graph.Stop();
            }
            if (_particles != null)
            {
                _particles.SendEvent(activationOnly ? "OnActivate" : "OnBind");
            }
            RenderAtTime(0.0f, -1.0f);
        }

        /// <summary>
        /// 兵装データの半径をリング、円柱、GPU粒子へ共通で適用します。
        /// </summary>
        public void SetEffectRadius(float radius)
        {
            if (_profile == null || float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0.0f)
            {
                return;
            }
            _radius = radius;
            _groundRing.transform.localScale = Vector3.one * radius * _profile.RingExpansionScale * 2.6f;
            if (_fieldColumn != null)
            {
                _fieldColumn.transform.localScale = new Vector3(radius, _profile.FieldHeight, radius);
            }
            foreach (VisualEffect graph in new[] { _particles, _release })
            {
                if (graph == null)
                {
                    continue;
                }
                graph.transform.localScale = new Vector3(radius, _profile.FieldHeight, radius);
            }
        }

        /// <summary>
        /// ゲーム側の解除通知に従い、維持Spawnを止めて一度だけ解除粒子を生成します。
        /// </summary>
        public void PlayRelease()
        {
            if (IsReleasing || _profile == null)
            {
                return;
            }
            _releasedAt = Time.time;
            if (_particles != null)
            {
                _particles.SendEvent("OnRelease");
                _particles.Stop();
            }
            if (_isVisible && _release != null)
            {
                _release.SendEvent("OnRelease");
            }
        }

        /// <summary>
        /// 対象の向きと独立して接地点と法線へ配置します。
        /// </summary>
        public void SetPose(Vector3 position, Vector3 normal)
        {
            transform.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, normal));
        }

        /// <summary>
        /// 不可視対象の位置が漏れないよう、粒子を消去して全描画を切り替えます。
        /// </summary>
        public void SetVisible(bool isVisible)
        {
            if (_isVisible == isVisible)
            {
                return;
            }
            _isVisible = isVisible;
            _groundRing.enabled = isVisible;
            if (_fieldColumn != null)
            {
                _fieldColumn.enabled = isVisible && !_activationOnly;
            }
            if (!isVisible)
            {
                ResetGraph(_particles);
                ResetGraph(_release);
            }
            else if (!IsReleasing && _particles != null)
            {
                _particles.SendEvent(_activationOnly ? "OnActivate" : "OnBind");
            }
        }

        /// <summary>
        /// ゲーム時間でアニメーションを更新し、解除演出後にプールへ返却します。
        /// </summary>
        private void Update()
        {
            if (_profile == null)
            {
                return;
            }
            float elapsed = Time.time - _startedAt;
            if (_activationOnly && elapsed >= _profile.ActivationDuration)
            {
                PlayRelease();
            }
            float releaseElapsed = IsReleasing ? Time.time - _releasedAt : -1.0f;
            RenderAtTime(elapsed, releaseElapsed);
            if (releaseElapsed >= _profile.ReleaseDuration && _owner != null)
            {
                _owner.Return(this);
            }
        }

        /// <summary>
        /// 描画時刻を指定します。拘束時間の決定やUnitの操作は行いません。
        /// </summary>
        public void RenderAtTime(float elapsed, float releaseElapsed)
        {
            float fade = releaseElapsed < 0.0f ? 1.0f : 1.0f - Mathf.Clamp01(releaseElapsed / _profile.ReleaseDuration);
            _properties.SetColor("_MainColor", _profile.MainColor);
            _properties.SetColor("_GlowColor", _profile.GlowColor);
            _properties.SetFloat("_Elapsed", elapsed);
            _properties.SetFloat("_Fade", fade);
            _properties.SetFloat("_Radius", _radius);
            _properties.SetFloat("_Width", _profile.RingWidth);
            _properties.SetFloat("_Expansion", _profile.RingExpansionScale);
            _properties.SetFloat("_Canvas", _radius * _profile.RingExpansionScale * 2.6f);
            _properties.SetFloat("_Opacity", _profile.FieldOpacity);
            _properties.SetFloat("_Quality", QualitySettings.GetQualityLevel() == 0 ? 0.0f : 1.0f);
            _properties.SetFloat("_Release", releaseElapsed < 0.0f ? 0.0f : 1.0f - fade);
            _groundRing.SetPropertyBlock(_properties);
            _groundRing.enabled = _isVisible && fade > 0.0f;
            if (_fieldColumn != null)
            {
                _fieldColumn.SetPropertyBlock(_properties);
                _fieldColumn.enabled = _isVisible && !_activationOnly && fade > 0.0f;
            }
        }

        /// <summary>
        /// 強制終了時やプール返却時に、残存粒子と描画を消去します。
        /// </summary>
        public void ForceStop()
        {
            ResetGraph(_particles);
            ResetGraph(_release);
            _groundRing.enabled = false;
            if (_fieldColumn != null)
            {
                _fieldColumn.enabled = false;
            }
            _profile = null;
            _releasedAt = -1.0f;
        }

        /// <summary>
        /// 外部から無効化された場合もGPU粒子を残しません。
        /// </summary>
        private void OnDisable()
        {
            if (_groundRing != null)
            {
                ForceStop();
            }
        }

        /// <summary>
        /// 粒子バッファを初期化し、自動再生も停止します。
        /// </summary>
        private static void ResetGraph(VisualEffect graph)
        {
            if (graph != null)
            {
                graph.SendEvent("OnForceStop");
                graph.Reinit();
                graph.Stop();
            }
        }
    }
}
