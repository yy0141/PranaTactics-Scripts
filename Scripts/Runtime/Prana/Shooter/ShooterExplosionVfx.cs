using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Pranam;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 球状の黄色い閃光が炎へ変わり、煙を残して消えるイラプトの爆発を描画します。
    /// </summary>
    internal static class ShooterExplosionVfx
    {
        /// <summary>
        /// ビルドでも参照を保持する爆発専用マテリアルのResourcesパスです。
        /// </summary>
        private const string k_MaterialPath = "VFX/EruptExplosion";

        /// <summary>
        /// 戦闘中のUnitカメラが描画するエフェクトのレイヤー名です。
        /// </summary>
        private const string k_EffectLayerName = "Trigger";

        private const int k_MaxSmokeBillboards = 4;
        private const float k_DefaultSmokeSpread = 1.5f;
        private const int k_MaxActiveExplosions = 6;
        private const float k_MergeSeconds = 0.12f;
        private const float k_MaxSparkScreenSize = 0.12f;
        private const float k_SecondarySmokeFadeStart = 0.22f;
        private static readonly List<ShooterExplosionVfxPlayback> s_activeExplosions = new(k_MaxActiveExplosions);

        /// <summary>
        /// 全ての爆発で共有する描画マテリアルです。
        /// </summary>
        private static Material s_material;
        private static Mesh s_billboardMesh;

        /// <summary>
        /// 生成者のワールドルート配下に、着弾地点を中心とする爆発と火花を生成します。
        /// </summary>
        public static void Play(Vector3 origin, ShooterExplosionSettings settings, Transform worldRoot, bool grounded = false)
        {
            if (settings == null)
            {
                throw new System.ArgumentNullException(nameof(settings));
            }

            if (worldRoot == null || !CanDisplay(origin, settings.Radius, worldRoot))
            {
                return;
            }

            int effectLayer = LayerMask.NameToLayer(k_EffectLayerName);
            if (effectLayer < 0)
            {
                Debug.LogError("イラプトの爆発VFX用のTriggerレイヤーが見つかりません。");
                return;
            }

            if (s_material == null)
            {
                s_material = Resources.Load<Material>(k_MaterialPath);
            }

            if (s_material == null)
            {
                Debug.LogError("イラプトの爆発マテリアルが見つかりません。");
                return;
            }

            var root = new GameObject("Erupt Explosion");
            root.layer = effectLayer;
            root.transform.position = origin;
            root.transform.SetParent(worldRoot, true);
            Renderer[] billboards = CreateBillboards(root.transform, settings, grounded);
            ParticleSystem sparks = CreateSparks(root.transform, settings);
            ShooterExplosionVfxPlayback playback = root.AddComponent<ShooterExplosionVfxPlayback>();
            playback.Initialize(sparks, billboards);
            if (Application.isPlaying)
            {
                s_activeExplosions.Add(playback);
                Object.Destroy(root, settings.VfxLifetime + 0.1f);
            }
        }

        /// <summary>
        /// 同時に表示する爆発を制限し、近接した直後の着弾は既存の演出にまとめます。
        /// </summary>
        private static bool CanDisplay(Vector3 origin, float radius, Transform worldRoot)
        {
            if (!Application.isPlaying)
            {
                return true;
            }

            s_activeExplosions.RemoveAll(effect => effect == null);
            float mergeDistance = radius * 0.35f;
            foreach (ShooterExplosionVfxPlayback effect in s_activeExplosions)
            {
                if (effect.transform.parent == worldRoot &&
                    (effect.transform.position - origin).sqrMagnitude <= mergeDistance * mergeDistance &&
                    effect.AgeSeconds < k_MergeSeconds)
                {
                    return false;
                }
            }
            return s_activeExplosions.Count < k_MaxActiveExplosions;
        }

        /// <summary>
        /// 爆心に煙を残し、周囲の煙を球状に広げます。地表では上半球を使います。
        /// </summary>
        private static Renderer[] CreateBillboards(Transform parent, ShooterExplosionSettings settings, bool grounded)
        {
            int smokeCount = Mathf.Min(k_MaxSmokeBillboards, Mathf.CeilToInt(settings.SmokeDensity));
            float smokeSizeScale = settings.SmokeExpansionMultiplier / k_DefaultSmokeSpread;
            float smokeCoreDiameter = settings.Radius * 2.45f * smokeSizeScale;
            var renderers = new Renderer[1 + smokeCount];
            float fireDiameter = settings.Radius * 2.8f * settings.FireSizeMultiplier;
            renderers[0] = CreateBillboard(parent, settings, false, Vector3.zero, fireDiameter, 0.0f, 0.0f, grounded);
            for (int index = 0; index < smokeCount; index++)
            {
                Vector3 motion = Vector3.up * smokeCoreDiameter * 0.08f;
                float diameter = smokeCoreDiameter;
                if (index > 0)
                {
                    float angle = (index - 1) * (2.0f * Mathf.PI / 3.0f);
                    float elevation = (index - 2) * 0.48f;
                    if (grounded)
                    {
                        elevation = 0.04f + (index - 1) * 0.07f;
                    }
                    float horizontal = Mathf.Sqrt(1.0f - elevation * elevation);
                    var direction = new Vector3(Mathf.Cos(angle) * horizontal, elevation, Mathf.Sin(angle) * horizontal);
                    float spread = 0.30f + 0.06f * settings.SmokeIrregularity;
                    motion += direction * (smokeCoreDiameter * spread);
                    diameter *= 0.68f + 0.08f * index;
                }

                if (grounded)
                {
                    motion.y *= 0.40f;
                }

                renderers[index + 1] = CreateBillboard(parent, settings, true, motion, diameter,
                    smokeCoreDiameter, index * 0.055f, grounded);
            }

            return renderers;
        }

        /// <summary>
        /// 焼き込んだ炎または煙を、シェーダーでカメラへ向ける共有メッシュへ割り当てます。
        /// </summary>
        private static MeshRenderer CreateBillboard(Transform parent, ShooterExplosionSettings settings,
            bool smoke, Vector3 motion, float diameter, float smokeCoreDiameter, float phase, bool grounded)
        {
            var effect = new GameObject(smoke ? "Smoke" : "Fire", typeof(MeshFilter), typeof(MeshRenderer));
            effect.layer = parent.gameObject.layer;
            effect.transform.SetParent(parent, false);
            if (s_billboardMesh == null)
            {
                s_billboardMesh = CreateCurvedBillboardMesh();
            }

            effect.GetComponent<MeshFilter>().sharedMesh = s_billboardMesh;
            MeshRenderer renderer = effect.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = s_material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            float boundsRadius = motion.magnitude + Mathf.Max(diameter, smokeCoreDiameter) * (grounded ? 1.35f : 1.0f);
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * boundsRadius * 2.0f);

            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_UseSmokeFront", smoke ? 2.0f : 1.0f);
            properties.SetVector("_BillboardMotion", new Vector4(motion.x, motion.y, motion.z, diameter));
            float hasVisibleSmoke = settings.SmokeDensity > 0.0f && settings.SmokeColor.a > 0.0f ? 1.0f : 0.0f;
            float secondarySmokeFadeStart = smoke && phase > 0.0f ? k_SecondarySmokeFadeStart : 0.0f;
            properties.SetVector("_FlipbookSettings", new Vector4(
                phase, secondarySmokeFadeStart, hasVisibleSmoke, grounded ? 1.0f : 0.0f));
            properties.SetVector("_ExplosionTiming", new Vector4(0.0f, settings.VfxDuration, settings.SmokeDuration, settings.Radius));
            properties.SetVector("_SmokeTiming", new Vector4(
                settings.SmokeStartDelay, settings.SmokeTransitionDuration, smokeCoreDiameter, 0.0f));
            properties.SetVector("_SmokeAlphaTiming", new Vector4(
                settings.SmokeFadeInDuration, settings.SmokeFadeOutDuration, settings.VfxLifetime, 0.0f));
            properties.SetColor("_FlashColor", settings.FlashColor);
            properties.SetColor("_FireColor", settings.VfxColor);
            properties.SetColor("_SmokeColor", settings.SmokeColor);
            renderer.SetPropertyBlock(properties);
            return renderer;
        }

        /// <summary>
        /// 爆発と地形が一枚の平面で交差しないよう、カメラ側へ丸みを持たせた共有メッシュを作ります。
        /// </summary>
        private static Mesh CreateCurvedBillboardMesh()
        {
            const int subdivisions = 4;
            const int rowWidth = subdivisions + 1;
            var vertices = new Vector3[rowWidth * rowWidth];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[subdivisions * subdivisions * 6];
            for (int row = 0; row < rowWidth; row++)
            {
                for (int column = 0; column < rowWidth; column++)
                {
                    int vertex = row * rowWidth + column;
                    uv[vertex] = new Vector2((float)column / subdivisions, (float)row / subdivisions);
                    Vector2 offset = uv[vertex] - Vector2.one * 0.5f;
                    float depth = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - 4.0f * offset.sqrMagnitude)) * 0.30f;
                    vertices[vertex] = new Vector3(offset.x, offset.y, depth);
                }
            }

            int triangle = 0;
            for (int row = 0; row < subdivisions; row++)
            {
                for (int column = 0; column < subdivisions; column++)
                {
                    int vertex = row * rowWidth + column;
                    triangles[triangle++] = vertex;
                    triangles[triangle++] = vertex + rowWidth;
                    triangles[triangle++] = vertex + 1;
                    triangles[triangle++] = vertex + rowWidth;
                    triangles[triangle++] = vertex + rowWidth + 1;
                    triangles[triangle++] = vertex + 1;
                }
            }

            var mesh = new Mesh { name = "Curved Explosion Billboard", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>
        /// 爆心から飛び散る火花だけを粒子として生成します。
        /// </summary>
        private static ParticleSystem CreateSparks(Transform parent, ShooterExplosionSettings settings)
        {
            var effect = new GameObject("Sparks");
            effect.layer = parent.gameObject.layer;
            effect.transform.SetParent(parent, false);
            ParticleSystem particles = effect.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed = false;
            particles.randomSeed = 24691u;

            ParticleSystem.MainModule main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = settings.VfxDuration;
            main.startLifetime = new ParticleSystem.MinMaxCurve(settings.VfxDuration * 0.65f, settings.VfxDuration);
            float speed = settings.Radius / settings.VfxDuration;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed * 0.85f);
            main.startSize = new ParticleSystem.MinMaxCurve(settings.Radius * 0.015f, settings.Radius * 0.04f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = 10;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0.0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 10) });
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = settings.Radius * 0.05f;
            ParticleSystem.ColorOverLifetimeModule color = particles.colorOverLifetime;
            color.enabled = true;
            color.color = CreateSparkGradient(settings);
            ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1.0f, AnimationCurve.EaseInOut(0.0f, 0.3f, 1.0f, 0.0f));

            ParticleSystemRenderer renderer = effect.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = s_material;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2.5f;
            renderer.maxParticleSize = k_MaxSparkScreenSize;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return particles;
        }

        /// <summary>
        /// 火花の色と透明度を設定します。
        /// </summary>
        private static Gradient CreateSparkGradient(ShooterExplosionSettings settings)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(settings.FlashColor, 0.0f),
                    new GradientColorKey(settings.VfxColor, 0.25f),
                    new GradientColorKey(settings.VfxColor, 0.85f)
                },
                new[]
                {
                    new GradientAlphaKey(settings.FlashColor.a, 0.0f),
                    new GradientAlphaKey(settings.VfxColor.a * 0.9f, 0.25f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            return gradient;
        }
    }
}
