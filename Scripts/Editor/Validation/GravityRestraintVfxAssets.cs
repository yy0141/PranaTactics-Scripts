using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

using PranaTactics.Prana;
using PranaTactics.Pranam;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// プロジェクトのVFX GraphモデルAPIで重力罠のGPU粒子、材質、Prefabを生成します。
    /// </summary>
    public static class GravityRestraintVfxAssets
    {
        public const string AssetRoot = "Assets/Art/VFX/GravityRestraint";
        public const string DataPath = "Assets/Datas/TriggerAssets/Trapper/GravityRestraintTrap.asset";
        private const BindingFlags k_Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>
        /// 未作成のアセットのみ生成します。既存の調整値は保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/VFX/Build Gravity Restraint Assets %&g")]
        public static void Build()
        {
            Directory.CreateDirectory(AssetRoot);
            AssetDatabase.Refresh();
            Texture2D texture = CreateParticleTexture();
            VisualEffectAsset field = CreateGraph("VFX_GravityParticles", "OnBind", false, texture);
            VisualEffectAsset release = CreateGraph("VFX_GravityRelease", "OnRelease", true, texture);
            VisualEffectAsset activation = CreateGraph("VFX_GravityActivate", "OnActivate", true, texture);
            Material ring = CreateMaterial("GravityRing", "PranaTactics/VFX/Gravity Ring");
            Material column = CreateMaterial("GravityColumn", "PranaTactics/VFX/Gravity Column");
            Mesh ground = CreateGroundMesh();
            Mesh cylinder = CreateColumnMesh();
            GravityRestraintVfxController targetPrefab = CreateEffectPrefab(
                "PF_GravityRestraintTargetFX", ground, cylinder, ring, column, field, release);
            GravityRestraintVfxController activationPrefab = CreateEffectPrefab(
                "PF_GravityRestraintTrapFX", ground, null, ring, null, activation, null);
            var profile = AssetDatabase.LoadAssetAtPath<GravityRestraintEffectProfile>($"{AssetRoot}/GravityRestraintEffectProfile.asset");
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<GravityRestraintEffectProfile>();
                var settings = new SerializedObject(profile);
                settings.FindProperty("_targetPrefab").objectReferenceValue = targetPrefab;
                settings.FindProperty("_activationPrefab").objectReferenceValue = activationPrefab;
                settings.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(profile, $"{AssetRoot}/GravityRestraintEffectProfile.asset");
            }
            CreateTrap(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("GRAVITY RESTRAINT ASSETS READY: target/activation prefabs, GPU attraction/release graphs, materials, profile and trap data.");
        }

        /// <summary>
        /// 円形に減衰する粒子テクスチャを保存します。
        /// </summary>
        private static Texture2D CreateParticleTexture()
        {
            string path = $"{AssetRoot}/GravityParticle.png";
            if (!File.Exists(path))
            {
                var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                {
                    for (int x = 0; x < 32; x++)
                    {
                        float radius = new Vector2((x + 0.5f) / 16.0f - 1.0f, (y + 0.5f) / 16.0f - 1.0f).magnitude;
                        texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - radius), 2)));
                    }
                }
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// 既存の基本Graphを複製し、専用イベントとGPU上の螺旋軌道を設定します。
        /// </summary>
        private static VisualEffectAsset CreateGraph(string name, string eventName, bool burst, Texture2D texture)
        {
            string path = $"{AssetRoot}/{name}.vfx";
            VisualEffectAsset asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path);
            if (asset != null && File.ReadAllText(path).Contains("Gravity Spiral"))
            {
                return asset;
            }
            if (asset == null && !AssetDatabase.CopyAsset("Assets/Art/VFX/StealthBreak/StealthBreakPulse.vfx", path))
            {
                throw new InvalidOperationException("VFXの基本Graphを複製できません。");
            }
            asset = AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path);
            Type extensions = VfxType("VisualEffectObjectExtensions");
            object resource = extensions.GetMethod("GetResource", k_Flags).Invoke(null, new object[] { asset });
            Type resourceExtensions = VfxType("VisualEffectResourceExtensions");
            object graph = resourceExtensions.GetMethod("GetGraph", k_Flags).Invoke(null, new[] { resource });
            object[] contexts = Children(graph);
            object spawn = contexts.Single(context => context.GetType().Name == "VFXBasicSpawner");
            object initialize = contexts.Single(context => context.GetType().Name == "VFXBasicInitialize");
            object update = contexts.Single(context => context.GetType().Name == "VFXBasicUpdate");
            object output = contexts.Single(context => context.GetType().Name == "VFXPlanarPrimitiveOutput");
            foreach (object context in new[] { spawn, initialize, output })
            {
                foreach (object child in Children(context))
                {
                    Invoke(context, "RemoveChild", child, true);
                }
            }
            object rate = ScriptableObject.CreateInstance(VfxType(burst ? "VFXSpawnerBurst" : "VFXSpawnerConstantRate"));
            Invoke(spawn, "AddChild", rate, -1, true);
            SetSlot(rate, 0, burst ? 12.0f : 35.0f);
            object start = ScriptableObject.CreateInstance(VfxType("VFXBasicEvent"));
            Invoke(graph, "AddChild", start, -1, true);
            Invoke(start, "SetSettingValue", "eventName", eventName);
            Invoke(start, "LinkTo", spawn, 0, 0);
            object stop = ScriptableObject.CreateInstance(VfxType("VFXBasicEvent"));
            Invoke(graph, "AddChild", stop, -1, true);
            Invoke(stop, "SetSettingValue", "eventName", eventName == "OnRelease" ? "OnForceStop" : "OnRelease");
            Invoke(stop, "LinkTo", spawn, 0, 1);
            AddHlsl(initialize, "Gravity Initialize", @"void GravityInit(inout VFXAttributes attributes)
{
    float seed = frac(sin((float)attributes.particleId * 127.1 + 17.0) * 43758.5453);
    attributes.lifetime = 0.35 + seed * 0.35;
    attributes.size = 0.02 + seed * 0.02;
    attributes.color = float3(1.56, 1.46, 2.0);
    attributes.alpha = 0;
    attributes.position = float3(0, 0, 0);
}".Replace("0.35 + seed * 0.35", eventName == "OnRelease" ? "0.18 + seed * 0.1" : "0.35 + seed * 0.35"));
            string motion = eventName == "OnRelease"
                ? "float radial = 0.8 + t * 0.3; float height = t * 0.5;"
                : "float radial = 1.5 * (1 - t * t); float height = seed * (1 - t) * 0.8;";
            AddHlsl(update, "Gravity Spiral", @"void GravityMotion(inout VFXAttributes attributes)
{
    float seed = frac(sin((float)attributes.particleId * 127.1 + 17.0) * 43758.5453);
    float t = saturate(attributes.age / attributes.lifetime);
    float angle = seed * 6.283185 + t * 0.9;
    " + motion + @"
    attributes.position = float3(cos(angle) * radial, height, sin(angle) * radial);
    attributes.alpha = sin(t * 3.141593) * 0.8;
}");
            Invoke(update, "SetSettingValue", "ageParticles", true);
            Invoke(update, "SetSettingValue", "reapParticles", true);
            Invoke(update, "SetSettingValue", "integration", 1);
            object data = initialize.GetType().GetMethod("GetData", k_Flags, null, Type.EmptyTypes, null).Invoke(initialize, null);
            Invoke(data, "SetSettingValue", "capacity", (uint)128);
            object boundsSlot = Invoke(initialize, "GetInputSlot", 0);
            object bounds = Activator.CreateInstance(VfxType("AABox"));
            bounds.GetType().GetField("center").SetValue(bounds, new Vector3(0, 0.5f, 0));
            bounds.GetType().GetField("size").SetValue(bounds, new Vector3(4, 2, 4));
            boundsSlot.GetType().GetProperty("value").SetValue(boundsSlot, bounds);
            object textureSlot = Invoke(output, "GetInputSlot", 0);
            Invoke(textureSlot, "UnlinkAll", true, true);
            textureSlot.GetType().GetProperty("value").SetValue(textureSlot, texture);
            EditorUtility.SetDirty((UnityEngine.Object)graph);
            resourceExtensions.GetMethod("WriteAssetWithSubAssets", k_Flags).Invoke(null, new[] { resource });
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<VisualEffectAsset>(path);
        }

        /// <summary>
        /// パッケージ内の非公開エディター型を解決します。Runtimeからは使用しません。
        /// </summary>
        private static Type VfxType(string name)
        {
            return AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "Unity.VisualEffectGraph.Editor")
                .GetTypes().Single(type => type.Name == name && (name != "CustomHLSL" || type.Namespace == "UnityEditor.VFX.Block"));
        }

        /// <summary>
        /// 対象モデルの子要素をスナップショットとして取得します。
        /// </summary>
        private static object[] Children(object model)
        {
            return ((IEnumerable)VfxType("VFXModel").GetProperty("children", k_Flags | BindingFlags.DeclaredOnly)
                .GetValue(model)).Cast<object>().ToArray();
        }

        /// <summary>
        /// 引数数が一致するモデルAPIを実行します。
        /// </summary>
        private static object Invoke(object target, string method, params object[] arguments)
        {
            MethodInfo member = target.GetType().GetMethods(k_Flags).Single(info => info.Name == method &&
                !info.ContainsGenericParameters && info.GetParameters().Length == arguments.Length);
            return member.Invoke(target, arguments);
        }

        /// <summary>
        /// モデルの定数入力を設定します。
        /// </summary>
        private static void SetSlot(object model, int index, object value)
        {
            object slot = Invoke(model, "GetInputSlot", index);
            slot.GetType().GetProperty("value").SetValue(slot, value);
        }

        /// <summary>
        /// GPUで実行する粒子ブロックを追加します。
        /// </summary>
        private static void AddHlsl(object context, string name, string code)
        {
            var block = ScriptableObject.CreateInstance(VfxType("CustomHLSL"));
            Invoke(context, "AddChild", block, -1, true);
            Invoke(block, "SetSettingValue", "m_BlockName", name);
            Invoke(block, "SetSettingValue", "m_HLSLCode", code);
        }

        /// <summary>
        /// 共用材質を作成します。
        /// </summary>
        private static Material CreateMaterial(string name, string shaderName)
        {
            string path = $"{AssetRoot}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                {
                    throw new InvalidOperationException(shaderName);
                }
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        /// <summary>
        /// Colliderを含まない地表用Quadを作成します。
        /// </summary>
        private static Mesh CreateGroundMesh()
        {
            string path = $"{AssetRoot}/GravityGroundMesh.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Gravity Ground Quad" };
                mesh.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
                mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, path);
            }
            return mesh;
        }

        /// <summary>
        /// 上下の蓋を持たない低ポリゴン円柱を作成します。
        /// </summary>
        private static Mesh CreateColumnMesh()
        {
            string path = $"{AssetRoot}/GravityColumnMesh.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                return mesh;
            }
            var vertices = new Vector3[98];
            var uv = new Vector2[98];
            var indices = new int[288];
            for (int segment = 0; segment <= 48; segment++)
            {
                float angle = segment / 48.0f * Mathf.PI * 2.0f;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[segment * 2] = radial;
                vertices[segment * 2 + 1] = radial * 0.92f + Vector3.up;
                uv[segment * 2] = new Vector2(segment / 48.0f, 0);
                uv[segment * 2 + 1] = new Vector2(segment / 48.0f, 1);
                if (segment < 48)
                {
                    int first = segment * 2;
                    int offset = segment * 6;
                    indices[offset] = first;
                    indices[offset + 1] = first + 1;
                    indices[offset + 2] = first + 3;
                    indices[offset + 3] = first;
                    indices[offset + 4] = first + 3;
                    indices[offset + 5] = first + 2;
                }
            }
            mesh = new Mesh { name = "Gravity Open Column", vertices = vertices, uv = uv, triangles = indices };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>
        /// リングとフィールド、独立した維持・解除GraphをPrefabへ保存します。
        /// </summary>
        private static GravityRestraintVfxController CreateEffectPrefab(string name, Mesh ground, Mesh cylinder,
            Material ring, Material column, VisualEffectAsset particles, VisualEffectAsset release)
        {
            string path = $"{AssetRoot}/{name}.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                return existing.GetComponent<GravityRestraintVfxController>();
            }
            var root = new GameObject(name);
            try
            {
                root.layer = LayerMask.NameToLayer("Trigger");
                GravityRestraintVfxController controller = root.AddComponent<GravityRestraintVfxController>();
                var settings = new SerializedObject(controller);
                settings.FindProperty("_groundRing").objectReferenceValue = AddMesh(root, "Ground Ring", ground, ring);
                if (cylinder != null)
                {
                    settings.FindProperty("_fieldColumn").objectReferenceValue = AddMesh(root, "Field Column", cylinder, column);
                }
                settings.FindProperty("_particles").objectReferenceValue = AddGraph(root, "Gravity Particles", particles);
                if (release != null)
                {
                    settings.FindProperty("_release").objectReferenceValue = AddGraph(root, "Release VFX", release);
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<GravityRestraintVfxController>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 共用Meshと材質を参照する表示専用Rendererを追加します。
        /// </summary>
        private static MeshRenderer AddMesh(GameObject root, string name, Mesh mesh, Material material)
        {
            var child = new GameObject(name);
            child.layer = root.layer;
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        /// <summary>
        /// 専用イベントでのみ開始するGPU粒子を追加します。
        /// </summary>
        private static VisualEffect AddGraph(GameObject root, string name, VisualEffectAsset asset)
        {
            var child = new GameObject(name);
            child.layer = root.layer;
            child.transform.SetParent(root.transform, false);
            VisualEffect graph = child.AddComponent<VisualEffect>();
            graph.visualEffectAsset = asset;
            graph.initialEventName = "OnForceStop";
            return graph;
        }

        /// <summary>
        /// Trapper共通経路で使用する兵装データと罠Prefabを登録します。
        /// </summary>
        private static void CreateTrap(GravityRestraintEffectProfile profile)
        {
            var data = AssetDatabase.LoadAssetAtPath<GravityRestraintTrapperPranamData>(DataPath);
            if (data != null)
            {
                return;
            }
            data = ScriptableObject.CreateInstance<GravityRestraintTrapperPranamData>();
            AssetDatabase.CreateAsset(data, DataPath);
            var root = new GameObject("GravityRestraintTrap");
            try
            {
                root.layer = LayerMask.NameToLayer("Trigger");
                GravityRestraintTrap trap = root.AddComponent<GravityRestraintTrap>();
                var trapSettings = new SerializedObject(trap);
                trapSettings.FindProperty("_pranamData").objectReferenceValue = data;
                trapSettings.ApplyModifiedPropertiesWithoutUndo();
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Resources/Trion/Trapper/GravityRestraintTrap.prefab");
                var settings = new SerializedObject(data);
                settings.FindProperty("_pranamPrefab").objectReferenceValue = prefab;
                settings.FindProperty("_prefabResourcePath").stringValue = "Trion/Trapper/GravityRestraintTrap";
                settings.FindProperty("_displayName").stringValue = "Gravity Restraint Trap";
                settings.FindProperty("_effectProfile").objectReferenceValue = profile;
                settings.FindProperty("_triggerRange").intValue = 1;
                settings.FindProperty("_actionPointCost").intValue = 4;
                settings.FindProperty("_pranaCost").intValue = 5;
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
