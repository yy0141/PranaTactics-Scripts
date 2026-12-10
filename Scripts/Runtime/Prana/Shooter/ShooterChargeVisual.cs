using UnityEngine;
using UnityEngine.Rendering;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 手元に四方から集まるエネルギー粒子と、合流して成長する中心球を描画します。
    /// </summary>
    public sealed class ShooterChargeVisual
    {
        private readonly GameObject _root;
        private readonly Transform _core;
        private const int k_DirectionCount = 4;
        private const int k_ParticlesPerDirection = 6;

        private readonly Transform[] _incoming = new Transform[k_DirectionCount * k_ParticlesPerDirection];

        public ShooterChargeVisual(Transform parent, Mesh mesh, Material[] materials, int layer, uint renderingLayerMask)
        {
            _root = new GameObject("Shooter Charge");
            _root.transform.SetParent(parent, false);
            _core = CreateSphere("Core", mesh, materials, layer, renderingLayerMask);
            for (int index = 0; index < _incoming.Length; index++)
            {
                _incoming[index] = CreateSphere("Incoming Energy", mesh, materials, layer, renderingLayerMask);
            }
            Hide();
        }

        /// <summary>
        /// 飛来球を順に合流させ、取り込んだ量に応じて中心球を成長させます。
        /// </summary>
        public void Render(float seconds, float fireTime, Vector3 center, Quaternion rotation, float diameter)
        {
            _root.SetActive(true);
            _root.transform.SetPositionAndRotation(center, rotation);
            float chargeTime = Mathf.InverseLerp(ShooterAttackTiming.k_ChargeStartSeconds, fireTime - 0.06f, seconds);
            Vector3 scale = _root.transform.lossyScale;
            Vector3 worldDiameterToLocalScale = new Vector3(
                diameter / Mathf.Max(0.001f, Mathf.Abs(scale.x)),
                diameter / Mathf.Max(0.001f, Mathf.Abs(scale.y)),
                diameter / Mathf.Max(0.001f, Mathf.Abs(scale.z)));
            float charge = 0.0f;
            for (int index = 0; index < _incoming.Length; index++)
            {
                int side = index % k_DirectionCount;
                int wave = index / k_DirectionCount;
                float start = wave * 0.075f + side * 0.015f;
                float progress = Mathf.InverseLerp(start, start + 0.58f, chargeTime);
                charge += Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.55f, 1.0f, progress));
                Transform sphere = _incoming[index];
                bool isFlying = progress > 0.0f && progress < 1.0f;
                sphere.gameObject.SetActive(isFlying);
                if (!isFlying)
                {
                    continue;
                }

                float angle = side * (Mathf.PI * 0.5f) + Mathf.PI * 0.25f + (wave - 2.5f) * 0.15f;
                Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), (wave % 3 - 1) * 0.28f);
                float distance = (1.35f + wave * 0.13f) * diameter *
                    (1.0f - Mathf.SmoothStep(0.0f, 1.0f, progress));
                sphere.position = center + rotation * direction * distance;
                float envelope = Mathf.InverseLerp(0.0f, 0.15f, progress) *
                    (1.0f - Mathf.InverseLerp(0.70f, 1.0f, progress));
                sphere.localScale = worldDiameterToLocalScale * ((0.055f + (wave % 3) * 0.015f) * envelope);
            }
            _core.gameObject.SetActive(charge > 0.0f);
            _core.localScale = worldDiameterToLocalScale * Mathf.Sqrt(charge / _incoming.Length);
        }

        /// <summary>
        /// 発射時に充填表示を消します。
        /// </summary>
        public void Hide()
        {
            _root.SetActive(false);
        }

        /// <summary>
        /// 実ゲームの充填オブジェクトを破棄します。
        /// </summary>
        public void Destroy()
        {
            Hide();
            Object.Destroy(_root);
        }

        private Transform CreateSphere(string name, Mesh mesh, Material[] materials, int layer, uint renderingLayerMask)
        {
            var sphere = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            sphere.layer = layer;
            sphere.transform.SetParent(_root.transform, false);
            sphere.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.renderingLayerMask = renderingLayerMask;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return sphere.transform;
        }

    }
}
