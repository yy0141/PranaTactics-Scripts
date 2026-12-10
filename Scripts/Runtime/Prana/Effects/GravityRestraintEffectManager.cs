using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Prana
{
    /// <summary>
    /// シーン内の重力VFXをPrefab別に再利用し、シーン終了時にプールも破棄します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityRestraintEffectManager : MonoBehaviour
    {
        private static readonly Dictionary<Scene, GravityRestraintEffectManager> s_managers = new();
        private readonly Dictionary<GravityRestraintVfxController, Stack<GravityRestraintVfxController>> _pools = new();
        private readonly Dictionary<GravityRestraintVfxController, GravityRestraintVfxController> _sources = new();

        /// <summary>
        /// 指定シーンに属する表示専用プールを取得します。
        /// </summary>
        public static GravityRestraintEffectManager GetOrCreate(Scene scene)
        {
            if (s_managers.TryGetValue(scene, out GravityRestraintEffectManager manager) && manager != null)
            {
                return manager;
            }
            var root = new GameObject("Gravity Restraint Effects");
            SceneManager.MoveGameObjectToScene(root, scene);
            manager = root.AddComponent<GravityRestraintEffectManager>();
            s_managers[scene] = manager;
            return manager;
        }

        /// <summary>
        /// 罠の起動地点に短い収縮演出を表示します。
        /// </summary>
        public void PlayActivate(Vector3 position, GravityRestraintEffectProfile profile, float radius)
        {
            if (profile == null || profile.ActivationPrefab == null ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0.0f)
            {
                return;
            }
            GravityRestraintVfxController effect = Rent(profile.ActivationPrefab);
            effect.PlayBind(profile, true, radius);
            effect.SetPose(position + Vector3.up * profile.GroundOffset, Vector3.up);
        }

        /// <summary>
        /// 対象フィールド用のPrefabを貸し出します。
        /// </summary>
        public GravityRestraintVfxController PlayBind(GravityRestraintEffectProfile profile, float radius)
        {
            if (profile == null || profile.TargetPrefab == null ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0.0f)
            {
                return null;
            }
            GravityRestraintVfxController effect = Rent(profile.TargetPrefab);
            effect.PlayBind(profile, false, radius);
            return effect;
        }

        /// <summary>
        /// 終了したVFXを初期化して返却します。保持数をPrefabごとに12個までに制限します。
        /// </summary>
        public void Return(GravityRestraintVfxController effect)
        {
            if (effect == null || !_sources.TryGetValue(effect, out GravityRestraintVfxController source) ||
                !effect.gameObject.activeSelf)
            {
                return;
            }
            effect.ForceStop();
            effect.gameObject.SetActive(false);
            Stack<GravityRestraintVfxController> pool = _pools[source];
            if (pool.Count < 12)
            {
                pool.Push(effect);
            }
            else
            {
                _sources.Remove(effect);
                Destroy(effect.gameObject);
            }
        }

        /// <summary>
        /// 非アクティブなインスタンスを再利用し、必要な場合のみ生成します。
        /// </summary>
        private GravityRestraintVfxController Rent(GravityRestraintVfxController source)
        {
            if (!_pools.TryGetValue(source, out Stack<GravityRestraintVfxController> pool))
            {
                pool = new Stack<GravityRestraintVfxController>();
                _pools.Add(source, pool);
            }
            GravityRestraintVfxController effect = pool.Count > 0 ? pool.Pop() : Instantiate(source, transform);
            _sources[effect] = source;
            effect.SetOwner(this);
            effect.gameObject.SetActive(true);
            return effect;
        }

        /// <summary>
        /// 終了済みシーンへの参照を残しません。
        /// </summary>
        private void OnDestroy()
        {
            if (s_managers.TryGetValue(gameObject.scene, out GravityRestraintEffectManager manager) && manager == this)
            {
                s_managers.Remove(gameObject.scene);
            }
        }
    }
}
