using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実際の物理Colliderを使用し、イラプトの減衰、直撃とシールド吸収を検証します。
    /// </summary>
    public static class ShooterExplosionValidation
    {
        /// <summary>
        /// 通常のシーンから離れた検証領域の中心です。
        /// </summary>
        private static readonly Vector3 s_origin = new Vector3(10000.0f, 10000.0f, 10000.0f);

        /// <summary>
        /// 今回の検証で生成した一時オブジェクトです。
        /// </summary>
        private static readonly List<GameObject> s_objects = new();

        /// <summary>
        /// EruptとFalleの粒子がFPSや一時的な停止によらず同じ状態になることを検証します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Validate Explosion VFX Frame Rates")]
        public static void RunVfxFrameRateComparison()
        {
            try
            {
                ValidateVfxQualitySettings();
                Material material = Resources.Load<Material>("VFX/EruptExplosion");
                Check(material != null && !ShaderUtil.ShaderHasError(material.shader),
                    "爆発シェーダーにエラーがあります。");
                ShooterPranamData erupt = AssetDatabase.LoadAssetAtPath<ShooterPranamData>(
                    "Assets/Datas/TriggerAssets/Shooter/Erupt.asset");
                ExplosiveTrapperPranamData falle = AssetDatabase.LoadAssetAtPath<ExplosiveTrapperPranamData>(
                    "Assets/Datas/TriggerAssets/Option/Trapper/Landmine.asset");
                Check(erupt != null && falle != null, "爆発設定が見つかりません。");
                var configurations = new List<ShooterExplosionSettings> { erupt.Explosion, falle.Explosion };
                foreach (ShooterExplosionSettings original in new[] { erupt.Explosion, falle.Explosion })
                {
                    foreach (string parameters in new[]
                    {
                        "{\"_smokeDensity\":0,\"_smokeExpansionMultiplier\":0.5}",
                        "{\"_smokeDensity\":0.5,\"_smokeExpansionMultiplier\":1,\"_fireSizeMultiplier\":1.5}",
                        "{\"_smokeDensity\":2,\"_smokeExpansionMultiplier\":2}",
                        "{\"_smokeDensity\":4,\"_smokeExpansionMultiplier\":8}"
                    })
                    {
                        ShooterExplosionSettings configuration = original.CreateSnapshot();
                        JsonConvert.PopulateObject(parameters, configuration);
                        configurations.Add(configuration);
                    }
                }

                foreach (ShooterExplosionSettings settings in configurations)
                {
                    foreach (double age in new[] { 0.1, 0.5, 1.0, 2.0, settings.VfxLifetime + 0.1 })
                    {
                        ParticleSystem.Particle[][] expected = SampleVfx(settings, age, 60);
                        foreach (int frameRate in new[] { 15, 30, 144, 0 })
                        {
                            ParticleSystem.Particle[][] actual = SampleVfx(settings, age, frameRate);
                            CompareParticles(expected, actual, $"age={age}, FPS={frameRate}");
                        }
                    }
                }

                Debug.Log("EXPLOSION VFX FRAME RATES PASSED: Erupt/Falle, 15/30/60/144 FPS, hitch, shader age, pause, lifetime.");
            }
            finally
            {
                ClearObjects();
            }
        }

        /// <summary>
        /// 各品質が実在するURP設定を使用し、爆発のHDR色を保持することを確認します。
        /// </summary>
        private static void ValidateVfxQualitySettings()
        {
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                RenderPipelineAsset pipeline = QualitySettings.GetRenderPipelineAssetAt(i);
                if (pipeline == null)
                {
                    pipeline = GraphicsSettings.defaultRenderPipeline;
                }

                Check(pipeline is UniversalRenderPipelineAsset universal && universal.supportsHDR,
                    $"{QualitySettings.names[i]}で爆発のHDR色を保持できません。");
            }
        }

        /// <summary>
        /// 指定FPSの描画時刻を再現し、同じ経過時間の粒子とシェーダーを取得します。
        /// </summary>
        private static ParticleSystem.Particle[][] SampleVfx(
            ShooterExplosionSettings settings, double age, int frameRate)
        {
            ClearObjects();
            Type factory = typeof(ShooterPranaBase).Assembly.GetType("PranaTactics.Prana.ShooterExplosionVfx", true);
            GameObject root = CreateExplosionVfx(factory, settings);
            Type playbackType = factory.Assembly.GetType("PranaTactics.Prana.ShooterExplosionVfxPlayback", true);
            Component playback = root.GetComponent(playbackType);
            MethodInfo simulate = playbackType.GetMethod("SimulateTo", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(playback != null && simulate != null, "固定刻みの再生処理がありません。");
            for (int frame = 1; frameRate > 0 && (double)frame / frameRate < age; frame++)
            {
                simulate.Invoke(playback, new object[] { (double)frame / frameRate });
            }

            simulate.Invoke(playback, new object[] { age });
            simulate.Invoke(playback, new object[] { age });
            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>();
            Check(systems.Length == 1 && systems[0].name == "Sparks", "火花以外の粒子が残っています。");
            ParticleSystem sparks = systems[0];
            Check(!sparks.useAutoRandomSeed && sparks.randomSeed != 0 && sparks.isPaused &&
                sparks.main.cullingMode == ParticleSystemCullingMode.AlwaysSimulate, "火花の固定刻み設定が不正です。");
            var particles = new ParticleSystem.Particle[sparks.particleCount];
            sparks.GetParticles(particles);
            float expectedAge = (float)Math.Floor(age * 30.0) / 30.0f;
            Check(expectedAge <= settings.VfxDuration + 1.0f / 30.0f || particles.Length == 0,
                "寿命後に火花が残っています。");

            MeshRenderer[] billboards = root.GetComponentsInChildren<MeshRenderer>();
            Check(billboards.Length == 1 + Mathf.CeilToInt(settings.SmokeDensity),
                "炎と煙のフリップブック枚数が不正です。");
            var properties = new MaterialPropertyBlock();
            foreach (MeshRenderer renderer in billboards)
            {
                renderer.GetPropertyBlock(properties);
                Near(properties.GetFloat("_ExplosionAge"), expectedAge, "フリップブックの経過時間");
                Vector4 flipbook = properties.GetVector("_FlipbookSettings");
                Near(flipbook.y, flipbook.x > 0.0f ? 0.22f : 0.0f, "周囲の煙だけを近距離で省略する設定");
                if (properties.GetFloat("_UseSmokeFront") > 1.5f)
                {
                    float coreDiameter = properties.GetVector("_SmokeTiming").z;
                    Near(coreDiameter / (settings.Radius * 2.45f),
                        settings.SmokeExpansionMultiplier / 1.5f, "拡散に合わせた煙の大きさ");
                    Vector4 motion = properties.GetVector("_BillboardMotion");
                    Check(new Vector3(motion.x, motion.y, motion.z).magnitude <= coreDiameter * 0.44f &&
                        motion.w >= coreDiameter * 0.75f && motion.w <= coreDiameter,
                        "煙の周囲層が中心層から離れすぎています。");
                }
                else
                {
                    Near(properties.GetVector("_BillboardMotion").w, settings.Radius * 2.8f * settings.FireSizeMultiplier,
                        "設定した炎の大きさ");
                }
            }

            return new[] { particles };
        }

        /// <summary>
        /// 同じ経過時間の粒子数、位置、速度、寿命、サイズ、回転と色を比較します。
        /// </summary>
        private static void CompareParticles(
            ParticleSystem.Particle[][] expected, ParticleSystem.Particle[][] actual, string label)
        {
            for (int stage = 0; stage < expected.Length; stage++)
            {
                Check(expected[stage].Length == actual[stage].Length, $"{label}: 粒子数が異なります。");
                for (int i = 0; i < expected[stage].Length; i++)
                {
                    ParticleSystem.Particle first = expected[stage][i];
                    ParticleSystem.Particle second = actual[stage][i];
                    Check(first.randomSeed == second.randomSeed &&
                        Vector3.Distance(first.position, second.position) < 0.00001f &&
                        Vector3.Distance(first.velocity, second.velocity) < 0.00001f &&
                        Mathf.Abs(first.remainingLifetime - second.remainingLifetime) < 0.00001f &&
                        Vector3.Distance(first.startSize3D, second.startSize3D) < 0.00001f &&
                        Vector3.Distance(first.rotation3D, second.rotation3D) < 0.00001f &&
                        first.startColor.Equals(second.startColor),
                        $"{label}: stage={stage}, particle={i} の状態が異なります。");
                }
            }
        }

        /// <summary>
        /// アセット、通信往復、球状の判定と各シールドの防御を検証します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Validate Erupt Explosion")]
        public static void Run()
        {
            ShooterPranamData validationData = null;
            try
            {
                ShooterPranamData data = AssetDatabase.LoadAssetAtPath<ShooterPranamData>(
                    "Assets/Datas/TriggerAssets/Shooter/Erupt.asset");
                Check(data != null && data.Explosion.Enabled, "イラプトの設定がありません。");
                Check(data.PrefabResourcePath == "Trion/Shooter/Erupt", "イラプト専用の弾Prefabを使用していません。");
                Check(data.PranamPrefab != null &&
                    data.PranamPrefab == Resources.Load<GameObject>(data.PrefabResourcePath) &&
                    data.PranamPrefab.GetComponent<Erupt>() != null &&
                    data.PranamPrefab.GetComponent<Gerade>() == null,
                    "弾Prefabの参照または射出コンポーネントが不正です。");
                ValidateProjectileInitialization(data);
                validationData = UnityEngine.Object.Instantiate(data);
                var validationSettings = new SerializedObject(validationData);
                validationSettings.FindProperty("_explosion._radius").floatValue = 5.0f;
                validationSettings.FindProperty("_explosion._falloffRatio").floatValue = 1.0f;
                validationSettings.ApplyModifiedPropertiesWithoutUndo();
                ValidateSettings(validationData);
                ValidateSphere(validationData);
                ValidateShield(validationData, true, 150.0f, false, false);
                ValidateShield(validationData, true, 25.0f, false, false);
                ValidateShield(validationData, false, 150.0f, false, false);
                ValidateShield(validationData, false, 25.0f, false, false);
                ValidateShield(validationData, true, 150.0f, true, false);
                ValidateShield(validationData, true, 150.0f, true, true);
                ValidateShield(validationData, false, 150.0f, true, false);
                ValidateShield(validationData, false, 25.0f, true, false);
                ValidateVfx(data);
                Debug.Log("ERUPT VALIDATION PASSED: settings, JSON, sphere, direct hit, deduplication, allies, Scutum, Parma, VFX.");
            }
            finally
            {
                ClearObjects();
                if (validationData != null)
                {
                    UnityEngine.Object.DestroyImmediate(validationData);
                }
            }
        }

        /// <summary>
        /// 減衰設定、発射時の複製とJSON通信往復を検証します。
        /// </summary>
        private static void ValidateSettings(ShooterPranamData data)
        {
            ShooterExplosionSettings settings = data.Explosion;
            Near(settings.CalculateDamage(100.0f, 0.0f), 100.0f, "爆心威力");
            Near(settings.CalculateDamage(100.0f, 2.5f), 50.0f, "半径中央の減衰");
            Near(settings.CalculateDamage(100.0f, 5.1f), 0.0f, "範囲外");
            var context = new PranamContext { Attack = 100.0f, Explosion = settings.CreateSnapshot() };
            JsonConvert.PopulateObject("{\"_fireSizeMultiplier\":1.5}", context.Explosion);
            PranamContext restored = JsonConvert.DeserializeObject<PranamContext>(JsonConvert.SerializeObject(context));
            Check(restored.Explosion.Enabled, "通信で爆発設定が失われました。");
            Near(restored.Explosion.Radius, settings.Radius, "通信後の半径");
            Near(restored.Explosion.VfxColor.r, settings.VfxColor.r, "通信後のHDR色");
            Near(restored.Explosion.FlashColor.g, settings.FlashColor.g, "通信後の閃光色");
            Near(restored.Explosion.FireSizeMultiplier, 1.5f, "通信後の炎の大きさ");
            Near(restored.Explosion.SmokeColor.a, settings.SmokeColor.a, "通信後の煙の透明度");
            Near(restored.Explosion.SmokeDuration, settings.SmokeDuration, "通信後の煙の寿命");
            Near(restored.Explosion.SmokeStartDelay, settings.SmokeStartDelay, "通信後の煙の開始時間");
            Near(restored.Explosion.SmokeTransitionDuration, settings.SmokeTransitionDuration, "通信後の煙の移行時間");
            Near(restored.Explosion.SmokeFadeInDuration, settings.SmokeFadeInDuration, "通信後の煙の濃くなる時間");
            Near(restored.Explosion.SmokeFadeOutDuration, settings.SmokeFadeOutDuration, "通信後の煙の薄くなる時間");
            Near(restored.Explosion.SmokeIrregularity, settings.SmokeIrregularity, "通信後の煙の不規則さ");
            Near(restored.Explosion.SmokeDensity, settings.SmokeDensity, "通信後の煙の密集率");
            Near(restored.Explosion.SmokeExpansionMultiplier, settings.SmokeExpansionMultiplier, "通信後の煙の拡散倍率");
            Check(!ReferenceEquals(context.Explosion, settings), "発射時の設定が共有されています。");
            var edited = new SerializedObject(data);
            float original = settings.FalloffRatio;
            try
            {
                edited.FindProperty("_explosion._falloffRatio").floatValue = 0.5f;
                edited.ApplyModifiedPropertiesWithoutUndo();
                Near(data.Explosion.CalculateDamage(100.0f, 5.0f), 50.0f, "減衰率の編集");
                Near(context.Explosion.FalloffRatio, original, "発射後の設定の固定");
            }
            finally
            {
                edited.Update();
                edited.FindProperty("_explosion._falloffRatio").floatValue = original;
                edited.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// 専用Prefabが爆発設定なしの生成情報でも初期化でき、通常の地面へ着弾することを検証します。
        /// </summary>
        private static void ValidateProjectileInitialization(ShooterPranamData data)
        {
            ClearObjects();
            GameObject instance = UnityEngine.Object.Instantiate(data.PranamPrefab, s_origin, Quaternion.identity);
            s_objects.Add(instance);
            Erupt projectile = instance.GetComponent<Erupt>();
            PranamBehavior behavior = CreateObject("Behavior", Vector3.zero).AddComponent<PranamBehavior>();
            var context = new PranamContext { PlayerId = 0, Attack = 100.0f, GeneratePosition = s_origin };
            projectile.Initialize(behavior, context);
            PranamContext runtimeState = (PranamContext)typeof(PranaBase)
                .GetProperty("Context", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(projectile);
            Check(context.Explosion == null, "Eruptの初期化で生成情報を書き換えています。");
            Check(runtimeState.Explosion != null && runtimeState.Explosion.Enabled,
                "Eruptの初期化で爆発設定が確定していません。");
            Check(!ReferenceEquals(runtimeState.Explosion, data.Explosion), "Prefabの設定が複製されていません。");
            Near(runtimeState.Explosion.Radius, data.Explosion.Radius, "専用Prefabの爆発半径");

            Collider surface = CreateObject("Ground", Vector3.forward).AddComponent<BoxCollider>();
            MethodInfo canExplode = typeof(Erupt).GetMethod("CanExplodeOnCollider",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)canExplode.Invoke(projectile, new object[] { surface }),
                "通常の地形Colliderへ着弾しても爆発しません。");
            surface.isTrigger = true;
            Check(!(bool)canExplode.Invoke(projectile, new object[] { surface }),
                "検出用のTriggerへ爆発しています。");

            ShooterExplosionSettings received = context.Explosion.CreateSnapshot();
            context.Explosion = received;
            projectile.Initialize(behavior, context);
            Check(ReferenceEquals(context.Explosion, received), "受信済みの爆発設定を上書きしています。");
        }

        /// <summary>
        /// 上下を含む球状範囲、直撃の満額と複数Colliderの集約を検証します。
        /// </summary>
        private static void ValidateSphere(ShooterPranamData data)
        {
            ClearObjects();
            Collider direct = CreateTarget(1, Vector3.zero);
            direct.gameObject.AddComponent<SphereCollider>().radius = 0.1f;
            CreateTarget(2, Vector3.up * 2.5f);
            CreateTarget(3, Vector3.down * 2.5f);
            CreateTarget(4, Vector3.right * 5.5f);
            CreateTarget(0, Vector3.forward);
            Dictionary<int, float> hits = Explode(data, direct, null);
            Near(hits[1], 100.0f, "直撃");
            Near(hits[2], 52.0f, "上方への爆風");
            Near(hits[3], 52.0f, "下方への爆風");
            Check(hits.Count == 3 && !hits.ContainsKey(0) && !hits.ContainsKey(4), "味方または範囲外へ命中しました。");
        }

        /// <summary>
        /// スクトゥムの全方向防御、パルマの向きと破壊時の残余ダメージを検証します。
        /// </summary>
        private static void ValidateShield(ShooterPranamData data, bool directHit,
            float health, bool useParma, bool reverse)
        {
            ClearObjects();
            CreateTarget(1, Vector3.forward * 2.0f);
            GameObject shieldObject = CreateObject("Shield", Vector3.forward);
            ShieldPranaBase shield;
            if (useParma)
            {
                BoxCollider box = shieldObject.AddComponent<BoxCollider>();
                box.size = new Vector3(2.0f, 2.0f, 0.2f);
                shieldObject.transform.forward = reverse ? Vector3.forward : Vector3.back;
                shield = shieldObject.AddComponent<Parma>();
            }
            else
            {
                shieldObject.AddComponent<SphereCollider>().radius = 1.2f;
                shield = shieldObject.AddComponent<Scutum>();
            }

            PranamBehavior behavior = CreateObject("Behavior", Vector3.zero).AddComponent<PranamBehavior>();
            shield.Initialize(behavior, new PranamContext { PlayerId = 1, Defense = health, IsMain = true });
            Dictionary<int, float> hits = Explode(data, null, directHit && !reverse ? shield : null);
            float blastDamage = 62.0f;
            float expected = useParma && reverse ? blastDamage : Mathf.Max(0.0f, blastDamage - health);
            Near(hits.TryGetValue(1, out float actual) ? actual : 0.0f, expected,
                $"{(useParma ? "Parma" : "Scutum")}, direct={directHit}, health={health}, reverse={reverse}");
            float shieldDamage = reverse ? 0.0f : directHit ? 100.0f : useParma ? 82.0f : 100.0f;
            Near(shield.GetPranaHealth(), Mathf.Max(0.0f, health - shieldDamage), "シールドへの一回のダメージ");
        }

        /// <summary>
        /// 実装のResolverに物理シーンと記録用コールバックを渡します。
        /// </summary>
        private static Dictionary<int, float> Explode(ShooterPranamData data,
            Collider direct, ShieldPranaBase shield)
        {
            Physics.SyncTransforms();
            var hits = new Dictionary<int, float>();
            Action<int, float> applyHit = (id, damage) =>
            {
                Check(!hits.ContainsKey(id), "同じユニットへの二重ダメージです。");
                hits.Add(id, damage);
            };
            Type type = typeof(ShooterPranaBase).Assembly.GetType("PranaTactics.Prana.ShooterExplosionResolver", true);
            object resolver = Activator.CreateInstance(type,
                new PranamContext { PlayerId = 0, Attack = 100.0f, Explosion = data.Explosion.CreateSnapshot() },
                applyHit, new Func<int, bool>(id => id == 0), 0.0f);
            type.GetMethod("Explode").Invoke(resolver, new object[] { s_origin, Vector3.forward, direct, shield });
            return hits;
        }

        /// <summary>
        /// 新規マテリアルのシェーダーと球状粒子の生成を検証します。
        /// </summary>
        private static void ValidateVfx(ShooterPranamData data)
        {
            Material material = Resources.Load<Material>("VFX/EruptExplosion");
            Check(material != null && material.shader != null && !ShaderUtil.ShaderHasError(material.shader),
                "爆発シェーダーにエラーがあります。");
            Type type = typeof(ShooterPranaBase).Assembly.GetType("PranaTactics.Prana.ShooterExplosionVfx", true);
            GameObject root = CreateExplosionVfx(type, data.Explosion);
            int effectLayer = LayerMask.NameToLayer("Trigger");
            Check(effectLayer >= 0 && root.layer == effectLayer,
                "爆発VFXが戦闘カメラに表示されるレイヤーではありません。");
            ValidateVfxCameras(effectLayer);
            Check(material.GetTexture("_Flipbook") is Texture2D atlas && atlas.width == 512 && atlas.height == 1024,
                "炎と煙のフリップブックが割り当てられていません。");
            ParticleSystem[] particles = root.GetComponentsInChildren<ParticleSystem>();
            Check(particles.Length == 1 && particles[0].gameObject.layer == effectLayer &&
                !particles[0].noise.enabled && particles[0].main.maxParticles == 10,
                "火花の構成が不正です。");
            MeshRenderer fire = root.transform.Find("Fire").GetComponent<MeshRenderer>();
            Check(fire.gameObject.layer == effectLayer && fire.sharedMaterial == material, "炎の描画設定が不正です。");
            var properties = new MaterialPropertyBlock();
            fire.GetPropertyBlock(properties);
            Near(properties.GetFloat("_UseSmokeFront"), 1.0f, "炎の描画層");
            Vector4 smokeTiming = properties.GetVector("_SmokeTiming");
            Near(smokeTiming.x, data.Explosion.SmokeStartDelay, "煙の開始時間");
            Near(smokeTiming.y, data.Explosion.SmokeTransitionDuration, "煙の移行時間");
            Near(properties.GetVector("_SmokeAlphaTiming").z, data.Explosion.VfxLifetime, "煙の寿命");

            GameObject groundEffect = CreateExplosionVfx(type, data.Explosion, grounded: true);
            MeshRenderer[] impactLayers = root.GetComponentsInChildren<MeshRenderer>();
            MeshRenderer[] groundLayers = groundEffect.GetComponentsInChildren<MeshRenderer>();
            Check(groundLayers.Length == impactLayers.Length, "地表用の描画枚数が変化しています。");
            for (int i = 0; i < groundLayers.Length; i++)
            {
                impactLayers[i].GetPropertyBlock(properties);
                Vector4 impactMotion = properties.GetVector("_BillboardMotion");
                groundLayers[i].GetPropertyBlock(properties);
                Vector4 groundMotion = properties.GetVector("_BillboardMotion");
                Near(properties.GetVector("_FlipbookSettings").w, 1.0f, "地表に合わせる描画設定");
                Check(groundMotion.y >= 0.0f, "地表の煙が地下に向かって広がっています。");
                Check(new Vector2(impactMotion.x, impactMotion.z).sqrMagnitude == 0.0f ||
                    new Vector2(groundMotion.x, groundMotion.z).sqrMagnitude > 0.0f, "地表の煙の奥行きが失われています。");
            }
        }

        /// <summary>
        /// 生成者のルートを指定し、爆発がその配下で着弾座標を保持することを検証します。
        /// </summary>
        private static GameObject CreateExplosionVfx(Type factory, ShooterExplosionSettings settings, bool grounded = false)
        {
            Transform worldRoot = CreateObject("PranamWorldRoot", Vector3.right * 3.0f).transform;
            factory.GetMethod("Play").Invoke(null, new object[] { s_origin, settings, worldRoot, grounded });
            Transform effect = worldRoot.Find("Erupt Explosion");
            Check(effect != null, "爆発VFXが生成者のルートにありません。");
            Check((effect.position - s_origin).sqrMagnitude < 0.0001f, "爆発VFXの着弾座標がずれています。");
            return effect.gameObject;
        }

        /// <summary>
        /// 実際のUnitカメラPrefabが爆発VFXのレイヤーを描画することを検証します。
        /// </summary>
        private static void ValidateVfxCameras(int effectLayer)
        {
            int cameraCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources" }))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (MicroUnitBehavior micro in prefab.GetComponentsInChildren<MicroUnitBehavior>(true))
                {
                    Camera camera = micro.UnitCamera;
                    Check(camera != null && (camera.cullingMask & (1 << effectLayer)) != 0,
                        $"Unitカメラが爆発VFXを描画しません。Prefab={prefab.name}");
                    cameraCount++;
                }
            }

            Check(cameraCount > 0, "爆発VFXの描画を検証するUnitカメラが見つかりません。");
        }

        /// <summary>
        /// 指定IDを持つ球状のダメージ対象を作成します。
        /// </summary>
        private static Collider CreateTarget(int id, Vector3 offset)
        {
            GameObject target = CreateObject("Target", offset);
            target.AddComponent<ShooterExplosionValidationTarget>().PlayerId = id;
            SphereCollider collider = target.AddComponent<SphereCollider>();
            collider.radius = 0.1f;
            return collider;
        }

        /// <summary>
        /// 検証領域へ一時オブジェクトを作成します。
        /// </summary>
        private static GameObject CreateObject(string name, Vector3 offset)
        {
            var instance = new GameObject(name);
            instance.transform.position = s_origin + offset;
            s_objects.Add(instance);
            return instance;
        }

        /// <summary>
        /// 例外発生時も検証用オブジェクトを全て破棄します。
        /// </summary>
        private static void ClearObjects()
        {
            foreach (GameObject instance in s_objects)
            {
                if (instance != null)
                {
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }

            s_objects.Clear();
        }

        /// <summary>
        /// 浮動小数点の誤差を許容して期待値と比較します。
        /// </summary>
        private static void Near(float actual, float expected, string label)
        {
            Check(Mathf.Abs(actual - expected) < 0.05f, $"{label}: expected={expected}, actual={actual}");
        }

        /// <summary>
        /// 検証に失敗した場合はバッチ実行を失敗させます。
        /// </summary>
        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
