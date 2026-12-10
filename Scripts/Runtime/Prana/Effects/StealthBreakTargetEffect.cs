using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 元のモデルのマテリアルを変更せず、スキニングを共有した干渉表示を重ねます。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StealthBreakTargetEffect : MonoBehaviour
    {
        private readonly List<Renderer> _overlays = new();
        private readonly List<Renderer> _sources = new();
        private MaterialPropertyBlock _properties;
        private StealthBreakEffectProfile _profile;
        private UnitBehavior _unit;
        private float _hitTime;
        private float _expiresAt;
        private bool _isStopping;

        /// <summary>
        /// Unityのメインスレッドで追加描画のプロパティを準備します。
        /// </summary>
        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
        }

        /// <summary>
        /// 再命中では同じ対象の演出を更新し、持続期限を短縮しません。
        /// </summary>
        public static void PlayHitRevealEffect(UnitBehavior target, float duration, StealthBreakEffectProfile profile)
        {
            GameObject model = target != null ? target.GetMicroUnitBehavior()?.GetModel() : null;
            if (model == null || profile == null || profile.RevealMaterial == null ||
                float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0.0f)
            {
                return;
            }
            StealthBreakTargetEffect effect = model.GetComponent<StealthBreakTargetEffect>();
            if (effect == null)
            {
                effect = model.AddComponent<StealthBreakTargetEffect>();
                effect._unit = target;
                effect.CreateOverlays(model, profile.RevealMaterial);
            }
            effect._profile = profile;
            effect._hitTime = Time.time;
            effect._expiresAt = Mathf.Max(effect._expiresAt, Time.time + duration);
            effect._isStopping = false;
        }

        /// <summary>
        /// 対象のアニメーションと形状を共有する薄い追加描画を生成します。
        /// </summary>
        private void CreateOverlays(GameObject model, Material material)
        {
            Renderer[] sources = model.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer source in sources)
            {
                if (source is not SkinnedMeshRenderer && source is not MeshRenderer)
                {
                    continue;
                }
                var overlayObject = new GameObject("Stealth Interference Overlay");
                overlayObject.transform.SetParent(source.transform, false);
                overlayObject.layer = source.gameObject.layer;
                Renderer overlay;
                int subMeshCount;
                if (source is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    SkinnedMeshRenderer copy = overlayObject.AddComponent<SkinnedMeshRenderer>();
                    copy.sharedMesh = skin.sharedMesh;
                    copy.bones = skin.bones;
                    copy.rootBone = skin.rootBone;
                    copy.localBounds = skin.localBounds;
                    overlay = copy;
                    subMeshCount = skin.sharedMesh.subMeshCount;
                }
                else if (source is MeshRenderer && source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    overlayObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    overlay = overlayObject.AddComponent<MeshRenderer>();
                    subMeshCount = filter.sharedMesh.subMeshCount;
                }
                else
                {
                    Destroy(overlayObject);
                    continue;
                }
                var materials = new Material[subMeshCount];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = material;
                }
                overlay.sharedMaterials = materials;
                overlay.shadowCastingMode = ShadowCastingMode.Off;
                overlay.receiveShadows = false;
                _sources.Add(source);
                _overlays.Add(overlay);
            }
        }

        /// <summary>
        /// デバフの解除時にフェードアウトを開始します。
        /// </summary>
        public void StopDebuffLoopEffect()
        {
            if (!_isStopping)
            {
                _isStopping = true;
                _expiresAt = Time.time;
            }
        }

        /// <summary>
        /// 命中時のグリッチから弱い周期点滅へ移行し、終了時に収束します。
        /// </summary>
        private void LateUpdate()
        {
            if (_unit == null || _profile == null || _unit.GetUnitStatus() == null || !_unit.GetUnitStatus().IsAlive)
            {
                Destroy(this);
                return;
            }
            if (!_unit.IsStealthSuppressed)
            {
                StopDebuffLoopEffect();
            }
            float fade = 1.0f - Mathf.Clamp01((Time.time - _expiresAt) / _profile.FadeDuration);
            if (fade <= 0.0f)
            {
                Destroy(this);
                return;
            }
            float flash = 1.0f - Mathf.Clamp01((Time.time - _hitTime) / _profile.RevealDuration);
            float pulse = 0.65f + 0.35f * Mathf.Sin((Time.time - _hitTime) * Mathf.PI * 2.0f / _profile.PulseInterval);
            _properties.SetColor("_MainColor", _profile.MainColor);
            _properties.SetFloat("_Flash", flash * fade);
            _properties.SetFloat("_Strength", _profile.LoopGlowIntensity * pulse * fade);
            for (int i = 0; i < _overlays.Count; i++)
            {
                Renderer overlay = _overlays[i];
                Renderer source = _sources[i];
                if (overlay == null || source == null)
                {
                    continue;
                }
                overlay.enabled = source.enabled;
                overlay.gameObject.layer = source.gameObject.layer;
                overlay.SetPropertyBlock(_properties);
            }
        }

        /// <summary>
        /// 非表示化や撃破で追加描画を残しません。
        /// </summary>
        private void OnDisable()
        {
            foreach (Renderer overlay in _overlays)
            {
                if (overlay != null)
                {
                    overlay.enabled = false;
                }
            }
            Destroy(this);
        }

        /// <summary>
        /// 所有する追加描画だけを削除します。
        /// </summary>
        private void OnDestroy()
        {
            foreach (Renderer overlay in _overlays)
            {
                if (overlay != null)
                {
                    Destroy(overlay.gameObject);
                }
            }
        }
    }
}
