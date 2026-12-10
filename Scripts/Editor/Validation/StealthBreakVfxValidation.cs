using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;

using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Unit;
using PranaTactics.Validation;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// ジャミング罠のアセット、GPU描画とステルス無効化契約を検証します。
    /// </summary>
    public static class StealthBreakVfxValidation
    {
        private const string k_ProfilePath = "Assets/Art/VFX/StealthBreak/StealthBreakEffectProfile.asset";

        /// <summary>
        /// 実際のアセットを読み込み、描画結果をPNGへ保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Stealth Break VFX %#F6")]
        public static async void Run()
        {
            StealthBreakEffectProfile profile = AssetDatabase.LoadAssetAtPath<StealthBreakEffectProfile>(k_ProfilePath);
            Check(profile != null && profile.PulseGraph != null && profile.PulseMaterial != null &&
                profile.RevealMaterial != null, "VFXアセットの参照がありません。");
            StealthBreakTrapperPranamData data = AssetDatabase.LoadAssetAtPath<StealthBreakTrapperPranamData>(
                "Assets/Datas/TriggerAssets/Trapper/StealthBreakTrap.asset");
            Check(data != null && data.EffectProfile == profile && data.PranamPrefab != null &&
                data.PranamPrefab.GetComponent<StealthBreakTrap>() != null &&
                Resources.Load<GameObject>(data.PrefabResourcePath) == data.PranamPrefab, "Trapper登録が不正です。");
            ValidateShader(profile.PulseMaterial.shader);
            ValidateShader(profile.RevealMaterial.shader);
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                StealthBreakTrapEffectController effect = StealthBreakTrapEffectController.PlayTrapActivateEffect(
                    Vector3.zero, data.EffectRadius, profile, scene);
                Check(effect != null && effect.GetComponent<VisualEffect>().HasTexture("EffectTexture"), "VFX Graphを再生できません。");
                Check(Mathf.Abs(Vector3.Dot(effect.transform.forward, Vector3.up)) > 0.99f, "パルスが地面と平行ではありません。");
                Check(effect.transform.position.y >= 0.2f, "パルスの床面からの余白が不足しています。");
                Check(effect.RenderAtTime(profile.ChargeDuration * 0.8f), "予兆がありません。");
                SaveTexture(effect, "charge");
                Check(effect.RenderAtTime(profile.ChargeDuration + profile.ExpansionDuration * 0.55f), "拡大がありません。");
                SaveTexture(effect, "pulse");
                EditorApplication.QueuePlayerLoopUpdate();
                await Task.Delay(500);
                SaveCamera(scene, effect);
                Check(effect.RenderAtTime(profile.ChargeDuration + profile.ExpansionDuration), "最大半径の表示がありません。");
                SaveTexture(effect, "pulse-full");
                SaveCamera(scene, effect);
                Check(!effect.RenderAtTime(profile.Lifetime + 0.1f), "終了しません。");
                SaveTexture(effect, "finished");
                Check(effect.GetComponentsInChildren<Collider>().Length == 0, "演出が物理判定へ干渉します。");
                foreach (float radius in new[] { 4.0f, 10.0f, 20.0f })
                {
                    ValidateEffectRadius(scene, profile, radius);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            ValidateSuppression();
            Debug.Log("STEALTH BREAK VALIDATION PASSED: asset references, shaders, VFX Graph, radius scaling 4/10/20, ground clearance, circular texture borders at full radius, near/far visibility, charge/pulse/fade, suppression/refresh/expiry.");
        }

        /// <summary>
        /// 最大まで広がったリングを読み戻し、描画半径が指定した効果半径に一致することを検証します。
        /// </summary>
        private static void ValidateEffectRadius(Scene scene, StealthBreakEffectProfile profile, float radius)
        {
            StealthBreakTrapEffectController effect = StealthBreakTrapEffectController.PlayTrapActivateEffect(
                Vector3.zero, radius, profile, scene);
            Check(effect != null, "半径検証用のVFXを生成できません。");
            var texture = (RenderTexture)effect.GetComponent<VisualEffect>().GetTexture("EffectTexture");
            var image = new Texture2D(texture.width, texture.height, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                effect.RenderAtTime(profile.ChargeDuration + profile.ExpansionDuration);
                RenderTexture.active = texture;
                image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                image.Apply();
                float peakBrightness = 0.0f;
                int peakX = texture.width / 2;
                for (int x = texture.width / 2; x < texture.width; x++)
                {
                    Color pixel = image.GetPixel(x, texture.height / 2);
                    float brightness = pixel.g + pixel.b;
                    if (brightness > peakBrightness)
                    {
                        peakBrightness = brightness;
                        peakX = x;
                    }
                }
                float renderedRadius = ((peakX + 0.5f) / texture.width - 0.5f) * effect.transform.lossyScale.x;
                float tolerance = profile.RingWidth * 0.5f + effect.transform.lossyScale.x / texture.width * 2.0f;
                Check(peakBrightness > 0.1f && Mathf.Abs(renderedRadius - radius) <= tolerance,
                    $"効果半径{radius}と描画されたリング半径{renderedRadius}が一致しません。");
                SaveTexture(effect, $"pulse-radius-{radius:0}");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(effect.gameObject);
            }
        }

        /// <summary>
        /// シェーダーのコンパイルエラーを検出します。
        /// </summary>
        private static void ValidateShader(Shader shader)
        {
            foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
            {
                Check(message.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error, message.message);
            }
        }

        /// <summary>
        /// 元の要求の保持、再命中による延長、無効値と終了時の復元を確認します。
        /// </summary>
        private static void ValidateSuppression()
        {
            var root = new GameObject("Suppression Validation");
            try
            {
                UnitBehavior unit = root.AddComponent<UnitBehavior>();
                unit.ApplySwitchStealth(1, true);
                Check(unit.IsStealthActive, "初期ステルスがありません。");
                unit.ApplyStealthSuppression(4.0f);
                Check(!unit.IsStealthActive && unit.IsStealthSuppressed, "干渉中もステルスです。");
                StealthSuppression suppression = root.GetComponent<StealthSuppression>();
                FieldInfo deadline = typeof(StealthSuppression).GetField("_expiresAt", BindingFlags.Instance | BindingFlags.NonPublic);
                float first = (float)deadline.GetValue(suppression);
                unit.ApplyStealthSuppression(1.0f);
                Check((float)deadline.GetValue(suppression) >= first, "短い再命中で期限が短縮されました。");
                unit.ApplyStealthSuppression(float.NaN);
                Check((float)deadline.GetValue(suppression) == first, "不正値が期限へ入りました。");
                unit.ApplySwitchStealth(1, true);
                Check(!unit.IsStealthActive, "干渉中の再発動を防げません。");
                deadline.SetValue(suppression, Time.time - 1.0f);
                Check(unit.IsStealthActive && !unit.IsStealthSuppressed, "終了後に現在のステルス要求へ戻りません。");
                unit.ApplyStealthSuppression(4.0f);
                unit.ApplySwitchStealth(1, false);
                deadline.SetValue(suppression, Time.time - 1.0f);
                Check(!unit.IsStealthActive, "終了後に停止済み兵装のステルスが復活しました。");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// GPUで合成したパルスを読み戻し、画像として保存します。
        /// </summary>
        private static void SaveTexture(StealthBreakTrapEffectController effect, string name)
        {
            var texture = (RenderTexture)effect.GetComponent<VisualEffect>().GetTexture("EffectTexture");
            SaveRenderTexture(texture, name);
        }

        /// <summary>
        /// 実際のVFX Graphを俯瞰カメラで描画します。
        /// </summary>
        private static void SaveCamera(Scene scene, StealthBreakTrapEffectController effect)
        {
            var cameraObject = new GameObject("Validation Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.transform.SetPositionAndRotation(new Vector3(0, 20, 0), Quaternion.Euler(90, 0, 0));
            camera.orthographic = true;
            camera.orthographicSize = 10;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.012f, 0.02f, 0.035f);
            var output = new RenderTexture(768, 768, 24);
            try
            {
                output.Create();
                camera.targetTexture = output;
                effect.GetComponent<VisualEffect>().Simulate(1.0f / 60.0f, 3);
                camera.Render();
                SaveRenderTexture(output, "graph-camera");
                camera.orthographicSize = 30;
                camera.Render();
                SaveRenderTexture(output, "graph-camera-far");
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager.MoveGameObjectToScene(floor, scene);
                floor.transform.position = new Vector3(0.0f, -0.5f, 0.0f);
                floor.transform.localScale = new Vector3(30.0f, 1.0f, 30.0f);
                var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                try
                {
                    floorMaterial.SetColor("_BaseColor", new Color(0.18f, 0.2f, 0.23f));
                    floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
                    camera.transform.position = new Vector3(12.0f, 15.0f, -15.0f);
                    camera.transform.LookAt(Vector3.zero);
                    camera.orthographicSize = 13.0f;
                    camera.Render();
                    SaveRenderTexture(output, "graph-camera-floor");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(floor);
                    UnityEngine.Object.DestroyImmediate(floorMaterial);
                }
            }
            finally
            {
                camera.targetTexture = null;
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
            }
        }

        /// <summary>
        /// 描画バッファを復元しながら検証用画像を書き込みます。
        /// </summary>
        private static void SaveRenderTexture(RenderTexture source, string name)
        {
            RenderTexture previous = RenderTexture.active;
            var image = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = source;
                image.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                image.Apply();
                Color32[] pixels = image.GetPixels32();
                if (name == "graph-camera" || name == "graph-camera-far" || name == "pulse" || name == "pulse-full")
                {
                    Check(Array.Exists(pixels, pixel => pixel.g > 64 && pixel.b > 64), "パルス描画が空です。");
                }
                if (name == "pulse-full")
                {
                    ValidateCircularBorder(pixels, source.width, source.height);
                }
                if (name == "finished")
                {
                    Check(!Array.Exists(pixels, pixel => pixel.a > 4), "終了後もパルスが残っています。");
                }
                Directory.CreateDirectory("tmp/stealth-break");
                File.WriteAllBytes($"tmp/stealth-break/{name}.png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        /// <summary>
        /// 四角い描画面の外周に発光も不透明度も残らないことを確認します。
        /// </summary>
        private static void ValidateCircularBorder(Color32[] pixels, int width, int height)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float normalizedX = (x + 0.5f) / width - 0.5f;
                    float normalizedY = (y + 0.5f) / height - 0.5f;
                    if (normalizedX * normalizedX + normalizedY * normalizedY < 0.25f &&
                        x > 0 && y > 0 && x < width - 1 && y < height - 1)
                    {
                        continue;
                    }
                    Color32 pixel = pixels[y * width + x];
                    Check(pixel.r == 0 && pixel.g == 0 && pixel.b == 0 && pixel.a == 0,
                        "円形の外側または四角い面の端に発光が残っています。");
                }
            }
        }

        /// <summary>
        /// 既存シーンを編集せず、専用のVFX確認用シーンを保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/VFX/Create Stealth Break Preview Scene")]
        public static void CreatePreviewScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            Scene original = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            try
            {
                StealthBreakEffectProfile profile = AssetDatabase.LoadAssetAtPath<StealthBreakEffectProfile>(k_ProfilePath);
                var cameraObject = new GameObject("Preview Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.transform.position = new Vector3(12, 15, -15);
                camera.transform.LookAt(Vector3.zero);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.012f, 0.02f, 0.035f);
                camera.orthographic = true;
                camera.orthographicSize = 11;
                var lightObject = new GameObject("Preview Light");
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 0.8f;
                light.transform.rotation = Quaternion.Euler(45, -30, 0);
                var root = new GameObject("Jamming Pulse Preview - 6 second loop");
                StealthBreakVfxPreview preview = root.AddComponent<StealthBreakVfxPreview>();
                var settings = new SerializedObject(preview);
                settings.FindProperty("_trapData").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<StealthBreakTrapperPranamData>(
                        "Assets/Datas/TriggerAssets/Trapper/StealthBreakTrap.asset");
                SerializedProperty targets = settings.FindProperty("_targets");
                targets.arraySize = 3;
                for (int i = 0; i < 3; i++)
                {
                    GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    target.name = $"Interference Target {i + 1}";
                    target.transform.position = new Vector3((i - 1) * 3, 1, i % 2 == 0 ? 2 : -3);
                    Renderer renderer = target.GetComponent<Renderer>();
                    renderer.sharedMaterials = new[] { renderer.sharedMaterial, profile.RevealMaterial };
                    targets.GetArrayElementAtIndex(i).objectReferenceValue = renderer;
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.SaveScene(scene, "Assets/Scenes/StealthBreakVfxPreview.unity");
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// 検証失敗を明示します。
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
