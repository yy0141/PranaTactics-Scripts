using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

using PranaTactics.Rendering.Outlines;
using PranaTactics.Unit;
using PranaTactics.Unit.Presentation;

namespace PranaTactics.Editor.Characters
{
    /// <summary>
    /// 提供された月白詩乃モデルの材質とアニメーションをミクロ用Prefabへ組み込みます。
    /// </summary>
    [InitializeOnLoad]
    public static class ShinoAnimationIntegration
    {
        /// <summary>
        /// アニメーションを追加したモデルの保存先です。
        /// </summary>
        private const string k_AssetRoot = "Assets/Art/Models/Characters/月白 詩乃/Animated";

        /// <summary>
        /// 差し替え対象のユニットPrefabです。
        /// </summary>
        private const string k_PrefabPath = "Assets/Resources/Model/月白 詩乃.prefab";

        /// <summary>
        /// 作業要求と検証結果を保存する場所です。
        /// </summary>
        private const string k_WorkRoot = "Artifacts/Characters/TsukishiroShino";

        /// <summary>
        /// 次に取り込み要求を確認する時刻です。
        /// </summary>
        private static double s_nextPoll;

        /// <summary>
        /// 同時に複数の処理を開始しないための状態です。
        /// </summary>
        private static bool s_isRunning;

        /// <summary>
        /// 専用要求ファイルを監視し、再コンパイル前に購読を解除します。
        /// </summary>
        static ShinoAnimationIntegration()
        {
            EditorApplication.update += CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload += Unsubscribe;
        }

        /// <summary>
        /// Editorが待機中の場合だけ、保存された取り込み要求を処理します。
        /// </summary>
        private static void CheckRequest()
        {
            if (s_isRunning || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup < s_nextPoll)
            {
                return;
            }

            s_nextPoll = EditorApplication.timeSinceStartup + 1.0;
            string request = k_WorkRoot + "/unity-integration.request";
            if (!File.Exists(request))
            {
                return;
            }

            s_isRunning = true;
            File.Move(request, request + ".started-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
            try
            {
                Execute();
            }
            catch (Exception exception)
            {
                File.WriteAllText(k_WorkRoot + "/unity-error.txt", exception.ToString());
                Debug.LogException(exception);
            }
            finally
            {
                s_isRunning = false;
            }
        }

        /// <summary>
        /// ドメイン再読み込み前にEditorイベントの購読を解除します。
        /// </summary>
        private static void Unsubscribe()
        {
            EditorApplication.update -= CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload -= Unsubscribe;
        }

        /// <summary>
        /// モデル・材質・Animatorを取り込み、Prefabを保存して検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Characters/Integrate Shino Animation")]
        public static void Execute()
        {
            Directory.CreateDirectory(k_WorkRoot);
            if (!File.Exists(k_WorkRoot + "/original-unit.prefab"))
            {
                File.Copy(k_PrefabPath, k_WorkRoot + "/original-unit.prefab");
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            IntegrateModel(k_AssetRoot, "Shino", k_PrefabPath, false);
            ValidateAndCapture();
            Debug.Log("[Shino animation] モデル差し替えとアニメーション検証が完了しました。");
        }

        /// <summary>
        /// キャラクターの材質と4動作を取り込み、ミクロ用Prefabへ反映します。
        /// </summary>
        internal static void IntegrateModel(string assetRoot, string stem, string prefabPath, bool validateHead)
        {
            PackMetallicSmoothness(assetRoot, stem);
            ConfigureModel(assetRoot, stem);
            Material material = CreateMaterial(assetRoot, stem);
            AnimatorController controller = CreateController(assetRoot, stem);
            ReplaceModel(assetRoot, stem, prefabPath, material, controller, validateHead);
        }

        /// <summary>
        /// 元の金属度と粗さをURPの金属度・滑らかさ形式へ変換します。
        /// </summary>
        private static void PackMetallicSmoothness(string assetRoot, string stem)
        {
            var metallic = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            var roughness = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            Texture2D packed = null;
            try
            {
                metallic.LoadImage(File.ReadAllBytes(assetRoot + "/" + stem + "_Metallic.png"));
                roughness.LoadImage(File.ReadAllBytes(assetRoot + "/" + stem + "_Roughness.png"));
                if (metallic.width != roughness.width || metallic.height != roughness.height)
                {
                    throw new InvalidOperationException("金属度と粗さのテクスチャ寸法が一致しません。");
                }

                Color32[] pixels = metallic.GetPixels32();
                Color32[] roughnessPixels = roughness.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color32(pixels[i].r, 0, 0, (byte)(255 - roughnessPixels[i].r));
                }

                packed = new Texture2D(metallic.width, metallic.height, TextureFormat.RGBA32, false, true);
                packed.SetPixels32(pixels);
                packed.Apply();
                File.WriteAllBytes(assetRoot + "/" + stem + "_MetallicSmoothness.png", packed.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(metallic);
                UnityEngine.Object.DestroyImmediate(roughness);
                if (packed != null)
                {
                    UnityEngine.Object.DestroyImmediate(packed);
                }
            }

            AssetDatabase.ImportAsset(assetRoot + "/" + stem + "_MetallicSmoothness.png", ImportAssetOptions.ForceSynchronousImport);
            ConfigureTexture(assetRoot, stem, "BaseColor", true, false);
            ConfigureTexture(assetRoot, stem, "Normal", false, true);
            ConfigureTexture(assetRoot, stem, "MetallicSmoothness", false, false);
        }

        /// <summary>
        /// テクスチャの色空間と用途を指定します。
        /// </summary>
        private static void ConfigureTexture(string assetRoot, string stem, string name, bool isColor, bool isNormal)
        {
            var importer = AssetImporter.GetAtPath(assetRoot + "/" + stem + "_" + name + ".png") as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"テクスチャがありません: {name}");
            }

            importer.sRGBTexture = isColor;
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.maxTextureSize = 4096;
            importer.alphaSource = name == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.SaveAndReimport();
        }

        /// <summary>
        /// 同じ骨格で再生する4クリップをGenericとして取り込みます。
        /// </summary>
        private static void ConfigureModel(string assetRoot, string stem)
        {
            var importer = AssetImporter.GetAtPath(assetRoot + "/" + stem + ".fbx") as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("アニメーション付きFBXがありません。");
            }

            importer.globalScale = 1.0f;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = true;
            importer.isReadable = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            string[] names = { "Idle", "Walk", "Run", "Airborne" };
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations
                .Where(clip => names.Any(name => clip.name.EndsWith(name, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            if (clips.Length != names.Length)
            {
                throw new InvalidOperationException("アニメーションクリップが不足しています。");
            }

            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = names.Single(name => clip.name.EndsWith(name, StringComparison.OrdinalIgnoreCase));
                clip.loopTime = true;
                clip.loopPose = true;
                clip.lockRootRotation = true;
                clip.lockRootPositionXZ = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionXZ = true;
                clip.keepOriginalPositionY = true;
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        /// <summary>
        /// 元のPBRテクスチャを使用する材質を作成します。
        /// </summary>
        private static Material CreateMaterial(string assetRoot, string stem)
        {
            string path = assetRoot + "/" + stem + "Body.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    throw new InvalidOperationException("URP Litが見つかりません。");
                }

                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            Texture2D baseColor = AssetDatabase.LoadAssetAtPath<Texture2D>(assetRoot + "/" + stem + "_BaseColor.png");
            Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(assetRoot + "/" + stem + "_Normal.png");
            Texture2D metallicSmoothness = AssetDatabase.LoadAssetAtPath<Texture2D>(assetRoot + "/" + stem + "_MetallicSmoothness.png");
            if (baseColor == null || normal == null || metallicSmoothness == null)
            {
                throw new InvalidOperationException("Unityで必要なテクスチャを読み込めませんでした。画像形式を確認してください。");
            }

            material.SetTexture("_BaseMap", baseColor);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_MetallicGlossMap", metallicSmoothness);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 1.0f);
            material.SetFloat("_BumpScale", 1.0f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>
        /// 待機・歩行・走行と空中表示のAnimatorを作成します。
        /// </summary>
        private static AnimatorController CreateController(string assetRoot, string stem)
        {
            string path = assetRoot + "/" + stem + "Locomotion.controller";
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null)
            {
                return controller;
            }

            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(assetRoot + "/" + stem + ".fbx").OfType<AnimationClip>().ToArray();
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Airborne", AnimatorControllerParameterType.Bool);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState ground = machine.AddState("Locomotion");
            var blend = new BlendTree
            {
                name = "GroundMovement",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Speed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(blend, controller);
            blend.AddChild(clips.Single(clip => clip.name == "Idle"), 0.0f);
            blend.AddChild(clips.Single(clip => clip.name == "Walk"), 0.45f);
            blend.AddChild(clips.Single(clip => clip.name == "Run"), 1.0f);
            ground.motion = blend;
            machine.defaultState = ground;
            AnimatorState air = machine.AddState("Airborne");
            air.motion = clips.Single(clip => clip.name == "Airborne");
            AnimatorStateTransition takeoff = ground.AddTransition(air);
            takeoff.hasExitTime = false;
            takeoff.duration = 0.12f;
            takeoff.AddCondition(AnimatorConditionMode.If, 0.0f, "Airborne");
            AnimatorStateTransition landing = air.AddTransition(ground);
            landing.hasExitTime = false;
            landing.duration = 0.12f;
            landing.AddCondition(AnimatorConditionMode.IfNot, 0.0f, "Airborne");
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        /// <summary>
        /// ミクロ用モデルだけを置換し、物理・輪郭・一人称表示の接続を維持します。
        /// </summary>
        private static void ReplaceModel(string assetRoot, string stem, string prefabPath, Material material, AnimatorController controller, bool validateHead)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                MicroUnitBehavior micro = root.GetComponentInChildren<MicroUnitBehavior>(true);
                if (micro == null || micro.Model == null)
                {
                    throw new InvalidOperationException("ミクロ用モデルの参照がありません。");
                }

                GameObject old = micro.Model;
                var model = new GameObject("Model");
                model.transform.SetParent(micro.transform, false);
                model.transform.localScale = old.transform.localScale;
                model.layer = old.layer;
                model.tag = old.tag;
                CopyComponents(old, model);
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(assetRoot + "/" + stem + ".fbx");
                var visual = PrefabUtility.InstantiatePrefab(source, model.transform) as GameObject;
                if (visual == null)
                {
                    throw new InvalidOperationException("FBXの生成に失敗しました。");
                }

                visual.name = "ShinoVisual";
                foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.layer = model.layer;
                }

                SkinnedMeshRenderer[] renderers = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (SkinnedMeshRenderer renderer in renderers)
                {
                    renderer.sharedMaterials = renderer.sharedMaterials
                        .Select(imported => ResolveModelMaterial(assetRoot, imported, material))
                        .ToArray();
                    renderer.updateWhenOffscreen = true;
                }

                if (validateHead)
                {
                    UnitAnimationBatchValidation.CheckHead(renderers);
                }

                Bounds bounds = GetBounds(renderers);
                float offset = Mathf.Abs(model.transform.lossyScale.y);
                visual.transform.localScale *= offset * 2.0f / bounds.size.y;
                bounds = GetBounds(renderers);
                visual.transform.position += new Vector3(
                    model.transform.position.x - bounds.center.x,
                    model.transform.position.y - offset - bounds.min.y,
                    model.transform.position.z - bounds.center.z);
                Animator animator = visual.GetComponent<Animator>() ?? visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                MicroUnitLocomotionView view = model.AddComponent<MicroUnitLocomotionView>();
                var viewSettings = new SerializedObject(view);
                viewSettings.FindProperty("_microUnit").objectReferenceValue = micro;
                viewSettings.FindProperty("_animator").objectReferenceValue = animator;
                viewSettings.ApplyModifiedPropertiesWithoutUndo();
                var microSettings = new SerializedObject(micro);
                microSettings.FindProperty("_model").objectReferenceValue = model;
                microSettings.ApplyModifiedPropertiesWithoutUndo();
                var unitSettings = new SerializedObject(root.GetComponentInChildren<UnitBehavior>(true));
                SerializedProperty bodies = unitSettings.FindProperty("_bodyMeshes");
                bodies.arraySize = renderers.Length;
                for (int i = 0; i < renderers.Length; i++)
                {
                    bodies.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
                }

                unitSettings.ApplyModifiedPropertiesWithoutUndo();
                if (validateHead)
                {
                    UnitAnimationBatchValidation.CheckClips(animator, renderers);
                }

                UnityEngine.Object.DestroyImmediate(old);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
                if (!saved)
                {
                    throw new InvalidOperationException("Prefabを保存できませんでした。");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// 元のテクスチャを維持し、髪と身体を分離した境界の内面には専用材質を設定します。
        /// </summary>
        private static Material ResolveModelMaterial(string assetRoot, Material imported, Material bodyMaterial)
        {
            string name = imported != null ? imported.name : string.Empty;
            Color color;
            switch (name)
            {
                case "ShinoHairLining":
                    color = new Color(0.62f, 0.60f, 0.59f);
                    break;
                case "ShinoClothLining":
                    color = new Color(0.015f, 0.020f, 0.023f);
                    break;
                case "ShinoSleeveLining":
                    color = new Color(0.74f, 0.73f, 0.70f);
                    break;
                case "ShinoSkinLining":
                    color = new Color(0.72f, 0.53f, 0.44f);
                    break;
                default:
                    return bodyMaterial;
            }
            string path = assetRoot + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(bodyMaterial) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", null);
            material.SetTexture("_BumpMap", null);
            material.SetTexture("_MetallicGlossMap", null);
            material.DisableKeyword("_NORMALMAP");
            material.DisableKeyword("_METALLICSPECGLOSSMAP");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", 0.0f);
            material.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// モデルの物理形状と輪郭表示の設定を引き継ぎます。
        /// </summary>
        private static void CopyComponents(GameObject source, GameObject target)
        {
            Rigidbody body = source.GetComponent<Rigidbody>();
            if (body != null)
            {
                EditorUtility.CopySerialized(body, target.AddComponent<Rigidbody>());
            }

            CapsuleCollider old = source.GetComponent<CapsuleCollider>();
            if (old != null)
            {
                CapsuleCollider collider = target.AddComponent<CapsuleCollider>();
                EditorUtility.CopySerialized(old, collider);
                collider.center = source.transform.localRotation * old.center;
                collider.direction = 1;
            }

            Outline outline = source.GetComponent<Outline>();
            if (outline != null)
            {
                EditorUtility.CopySerialized(outline, target.AddComponent<Outline>());
            }
        }

        /// <summary>
        /// 身体の描画範囲を取得します。
        /// </summary>
        private static Bounds GetBounds(Renderer[] renderers)
        {
            if (renderers.Length == 0)
            {
                throw new InvalidOperationException("身体レンダラーがありません。");
            }

            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
            }

            return bounds;
        }

        /// <summary>
        /// 接地位置・表示参照と各クリップの変形を検証し、確認画像を保存します。
        /// </summary>
        private static void ValidateAndCapture()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(k_PrefabPath);
            try
            {
                MicroUnitBehavior micro = root.GetComponentInChildren<MicroUnitBehavior>(true);
                SkinnedMeshRenderer[] renderers = micro.Model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Animator animator = micro.Model.GetComponentInChildren<Animator>(true);
                Bounds bounds = GetBounds(renderers);
                float foot = micro.Model.transform.position.y - Mathf.Abs(micro.Model.transform.lossyScale.y);
                if (Mathf.Abs(bounds.min.y - foot) > 0.02f || animator == null || animator.applyRootMotion)
                {
                    throw new InvalidOperationException("接地位置またはAnimator設定が不正です。");
                }

                SerializedProperty bodies = new SerializedObject(root.GetComponentInChildren<UnitBehavior>(true)).FindProperty("_bodyMeshes");
                if (bodies.arraySize != renderers.Length || bodies.GetArrayElementAtIndex(0).objectReferenceValue == null)
                {
                    throw new InvalidOperationException("一人称表示の身体参照がありません。");
                }

                var report = new StringBuilder();
                report.AppendLine("Shino animation integration: PASSED");
                ValidateHair(renderers, report);
                report.AppendLine($"Foot: {bounds.min.y:F4}; expected: {foot:F4}; root motion: {animator.applyRootMotion}");
                foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips.Distinct())
                {
                    if (clip.length <= 0.0f)
                    {
                        throw new InvalidOperationException($"空のクリップです: {clip.name}");
                    }

                    for (int sample = 0; sample < 8; sample++)
                    {
                        clip.SampleAnimation(animator.gameObject, clip.length * sample / 8.0f);
                        foreach (SkinnedMeshRenderer renderer in renderers)
                        {
                            var baked = new Mesh();
                            try
                            {
                                renderer.BakeMesh(baked);
                                if (baked.vertexCount == 0 || !float.IsFinite(baked.bounds.size.magnitude) || baked.bounds.size.magnitude > 100.0f)
                                {
                                    throw new InvalidOperationException($"変形結果が不正です: {clip.name}");
                                }
                            }
                            finally
                            {
                                UnityEngine.Object.DestroyImmediate(baked);
                            }
                        }
                    }

                    report.AppendLine($"{clip.name}: {clip.length:F3}s; 8 samples passed");
                }

                Capture(micro.Model);
                File.WriteAllText(k_WorkRoot + "/unity-validation.txt", report.ToString());
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// 分離した髪の全頂点が頭だけに追従し、専用の内面材質が設定されたことを検証します。
        /// </summary>
        private static void ValidateHair(SkinnedMeshRenderer[] renderers, StringBuilder report)
        {
            SkinnedMeshRenderer hair = renderers.FirstOrDefault(renderer => renderer.name == "ShinoHair");
            if (hair == null)
            {
                return;
            }
            if (renderers.Length != 2)
            {
                throw new InvalidOperationException("髪と身体の描画メッシュが分離されていません。");
            }
            foreach (BoneWeight weight in hair.sharedMesh.boneWeights)
            {
                if (weight.weight0 < 0.9999f || weight.weight1 > 0.0001f ||
                    hair.bones[weight.boneIndex0].name != "Head")
                {
                    throw new InvalidOperationException("髪に頭以外のボーンのウェイトが残っています。");
                }
            }
            if (!hair.sharedMaterials.Any(material => material != null && material.name == "ShinoHairLining"))
            {
                throw new InvalidOperationException("髪の分離境界の内面材質がありません。");
            }
            report.AppendLine($"Hair: separate renderer; {hair.sharedMesh.vertexCount} vertices; Head-only weights; lining assigned.");
            Transform head = hair.bones.First(bone => bone.name == "Head");
            var before = new Mesh();
            var after = new Mesh();
            Quaternion originalRotation = head.rotation;
            try
            {
                hair.BakeMesh(before);
                head.rotation = Quaternion.AngleAxis(80.0f, Vector3.up) * head.rotation;
                hair.BakeMesh(after);
                Vector3[] first = before.vertices;
                Vector3[] second = after.vertices;
                float maximumMovement = 0.0f;
                float maximumError = 0.0f;
                for (int i = 1; i < first.Length; i += Mathf.Max(1, first.Length / 256))
                {
                    maximumMovement = Mathf.Max(maximumMovement, Vector3.Distance(first[i], second[i]));
                    float distance = Vector3.Distance(first[0], first[i]);
                    if (distance > 0.001f)
                    {
                        maximumError = Mathf.Max(maximumError,
                            Mathf.Abs(Vector3.Distance(second[0], second[i]) / distance - 1.0f));
                    }
                }
                if (maximumMovement < 0.01f || maximumError > 0.0001f)
                {
                    throw new InvalidOperationException($"髪の頭回転への追従が不正です。移動={maximumMovement}; 伸長誤差={maximumError}");
                }
                report.AppendLine($"Hair yaw 80: movement={maximumMovement:F4}; relative distance error={maximumError:F7}");
            }
            finally
            {
                head.rotation = originalRotation;
                UnityEngine.Object.DestroyImmediate(before);
                UnityEngine.Object.DestroyImmediate(after);
            }
        }

        /// <summary>
        /// 元のシーンを変更せず、Unityの材質と各動作を撮影します。
        /// </summary>
        private static void Capture(GameObject source)
        {
            var preview = new PreviewRenderUtility();
            Texture2D image = null;
            try
            {
                GameObject model = UnityEngine.Object.Instantiate(source);
                model.transform.position = Vector3.zero;
                preview.AddSingleGO(model);
                foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.layer = 0;
                }

                Animator animator = model.GetComponentInChildren<Animator>(true);
                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                Bounds bounds = GetBounds(renderers);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = bounds.extents.y * 1.25f;
                preview.camera.nearClipPlane = 0.01f;
                preview.camera.farClipPlane = 100.0f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.18f, 0.20f, 0.23f);
                preview.camera.transform.position = bounds.center + new Vector3(2.0f, 0.4f, 8.0f);
                preview.camera.transform.LookAt(bounds.center);
                preview.lights[0].intensity = 1.5f;
                preview.lights[0].transform.rotation = Quaternion.Euler(40.0f, 210.0f, 0.0f);
                preview.lights[1].intensity = 1.0f;
                preview.lights[1].transform.rotation = Quaternion.Euler(340.0f, 20.0f, 0.0f);
                preview.ambientColor = new Color(0.5f, 0.5f, 0.5f);
                foreach (string name in new[] { "Idle", "Walk", "Run" })
                {
                    animator.runtimeAnimatorController.animationClips.First(clip => clip.name == name)
                        .SampleAnimation(animator.gameObject, 0.25f);
                    preview.BeginStaticPreview(new Rect(0.0f, 0.0f, 640.0f, 640.0f));
                    preview.Render(true);
                    image = preview.EndStaticPreview();
                    File.WriteAllBytes(k_WorkRoot + "/unity-" + name.ToLowerInvariant() + ".png", image.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(image);
                    image = null;
                }
            }
            finally
            {
                if (image != null)
                {
                    UnityEngine.Object.DestroyImmediate(image);
                }

                preview.Cleanup();
            }
        }

    }
}
