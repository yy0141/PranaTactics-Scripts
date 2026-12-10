using System;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;
using PranaTactics.Rendering;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 背景アセット、カメラ間の独立性、背景補間と実際のGPU描画を検証します。
    /// </summary>
    public static class GameplaySkyboxValidation
    {
        /// <summary>
        /// 検証用の描画画像を保存するディレクトリです。
        /// </summary>
        private const string k_OutputDirectory = "Logs/GameplaySkyboxes";

        /// <summary>
        /// 背景を検証し、視点別の描画画像を保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Gameplay Skyboxes %#F5")]
        public static void Run()
        {
            Directory.CreateDirectory(k_OutputDirectory);
            Material daylight = Resources.Load<Material>("Rendering/Skyboxes/NeighborhoodDaylight");
            Material tactical = Resources.Load<Material>("Rendering/Skyboxes/TacticalOverview");
            Check(daylight != null && tactical != null, "背景マテリアルがありません。");
            Check(daylight.shader == tactical.shader && daylight.HasProperty("_DayZenith") &&
                daylight.GetFloat("_CloudCoverage") > 0.0f, "昼の空の設定が不正です。");
            Check(daylight.GetFloat("_TacticalBlend") == 0.0f &&
                tactical.GetFloat("_TacticalBlend") == 1.0f, "視点別の混合率が不正です。");
            ValidateShader(daylight.shader);

            Scene scene = EditorSceneManager.NewPreviewScene();
            Material originalEnvironment = RenderSettings.skybox;

            try
            {
                Camera microCamera = CreateCamera(scene, "Micro Background");
                Camera macroCamera = CreateCamera(scene, "Macro Background");
                GameplayCameraBackground micro = GameplayCameraBackground.Configure(microCamera, false);
                GameplayCameraBackground.Configure(macroCamera, true);
                Skybox microSkybox = microCamera.GetComponent<Skybox>();
                Skybox macroSkybox = macroCamera.GetComponent<Skybox>();
                Check(micro != null && microSkybox.material == daylight && macroSkybox.material == tactical,
                    "カメラごとの背景設定が不正です。");
                Check(microCamera.clearFlags == CameraClearFlags.Skybox &&
                    macroCamera.clearFlags == CameraClearFlags.Skybox, "Skybox描画が有効ではありません。");

                for (int i = 0; i < 4; i++)
                {
                    microCamera.transform.rotation = Quaternion.Euler(0.0f, i * 90.0f, 0.0f);
                    SaveCamera(microCamera, $"micro-{i * 90}", 1280, 720);
                }

                RenderNeighborhood();

                microCamera.transform.rotation = Quaternion.Euler(-90.0f, 0.0f, 0.0f);
                SaveCamera(microCamera, "micro-zenith", 1280, 720);
                microCamera.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
                SaveCamera(microCamera, "micro-nadir", 1280, 720);
                macroCamera.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
                SaveCamera(macroCamera, "macro", 1280, 720);
                SaveCamera(macroCamera, "macro-wide", 1680, 720);
                SaveCamera(macroCamera, "macro-portrait", 720, 1280);
                macroCamera.orthographic = true;
                SaveCamera(macroCamera, "macro-orthographic", 1280, 720);

                microCamera.transform.rotation = Quaternion.identity;
                micro.SetTacticalBlend(0.5f);
                Check(microSkybox.material != daylight && microSkybox.material != tactical,
                    "共有マテリアルが補間に使用されています。");
                SaveCamera(microCamera, "transition-half", 1280, 720);
                micro.SetTacticalBlend(2.0f);
                Check(microSkybox.material.GetFloat("_TacticalBlend") == 1.0f,
                    "混合率の上限が不正です。");
                micro.SetTacticalBlend(-1.0f);
                Check(microSkybox.material.GetFloat("_TacticalBlend") == 0.0f,
                    "混合率の下限が不正です。");
                micro.RestoreView();
                Check(microSkybox.material == daylight && macroSkybox.material == tactical &&
                    daylight.GetFloat("_TacticalBlend") == 0.0f &&
                    tactical.GetFloat("_TacticalBlend") == 1.0f,
                    "補間後に共有マテリアルが変更されています。");
                Check(RenderSettings.skybox == originalEnvironment, "環境光用Skyboxが変更されています。");
                GameplayCameraBackground.Configure(microCamera, false);
                Check(microCamera.GetComponents<GameplayCameraBackground>().Length == 1 &&
                    microCamera.GetComponents<Skybox>().Length == 1, "背景コンポーネントが重複しています。");
                ValidateUnitCameraTransitions(scene);
                ValidateShader(daylight.shader);
                File.WriteAllText(Path.Combine(k_OutputDirectory, "validation.txt"),
                    "PASS: daylight resources, shader, neighborhood renders, per-camera backgrounds, blend isolation, " +
                    "clamping, restore, duplicate prevention, unchanged environment, GPU renders, " +
                    "unit prefab camera switching and bidirectional transitions.");
                Debug.Log("Gameplay Skybox validation passed.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 対戦シーンの照明と住宅街の地形を使い、地上と屋上付近から昼空を描画します。
        /// </summary>
        private static void RenderNeighborhood()
        {
            FieldDefinition field = AssetDatabase.LoadAssetAtPath<FieldDefinition>("Assets/Datas/BoardAssets/SketchNeighborhoodField.asset");
            Check(field != null && field.TerrainPrefab != null, "検証用の住宅街がありません。");
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/InGameScene.unity");
            try
            {
                PrefabUtility.InstantiatePrefab(field.TerrainPrefab, scene);
                Camera camera = CreateCamera(scene, "Neighborhood Daylight");
                camera.cullingMask = LayerMask.GetMask("Wall");
                GameplayCameraBackground.Configure(camera, false);
                camera.transform.SetPositionAndRotation(new Vector3(-166.25f, 3.2f, 189.0f), Quaternion.Euler(-8.0f, 29.0f, 0.0f));
                SaveCamera(camera, "micro-neighborhood-street", 1280, 720);
                camera.transform.SetPositionAndRotation(new Vector3(-123.5f, 53.0f, 275.0f), Quaternion.Euler(8.0f, -46.0f, 0.0f));
                SaveCamera(camera, "micro-neighborhood-roof", 1280, 720);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 実際のユニットPrefabで視点切り替え、双方向の補間と中断時の復元を検証します。
        /// </summary>
        private static void ValidateUnitCameraTransitions(Scene scene)
        {
            GameObject prefab = Resources.Load<GameObject>("Model/Bot");
            Check(prefab != null, "検証用ユニットがありません。");
            GameObject unitObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);

            try
            {
                MacroUnitBehavior macro = unitObject.GetComponentInChildren<MacroUnitBehavior>(true);
                MicroUnitBehavior micro = unitObject.GetComponentInChildren<MicroUnitBehavior>(true);
                Check(macro != null && micro != null, "ユニットの視点コンポーネントがありません。");
                macro.SwitchCamera(true);
                Check(macro.UnitCamera.GetComponent<Skybox>().material.GetFloat("_TacticalBlend") == 1.0f,
                    "マクロ視点の背景が設定されません。");
                Vector3 originalPosition = micro.UnitCamera.transform.localPosition;
                Quaternion originalRotation = micro.UnitCamera.transform.localRotation;
                float originalFarClip = micro.UnitCamera.farClipPlane;

                foreach (bool isAscending in new[] { false, true })
                {
                    var transition = new MicroPhaseCameraTransition(macro, micro, macro.UnitCamera.transform,
                        isAscending);
                    Skybox skybox = micro.UnitCamera.GetComponent<Skybox>();
                    Check(skybox != null && micro.UnitCamera.enabled && !macro.UnitCamera.enabled,
                        "視点移行に使用するカメラが不正です。");
                    Check(skybox.material.GetFloat("_TacticalBlend") == (isAscending ? 0.0f : 1.0f),
                        "視点移行開始時の背景が不正です。");
                    transition.Apply(0.5f);
                    Check(Mathf.Abs(skybox.material.GetFloat("_TacticalBlend") - 0.5f) < 0.001f,
                        "背景とカメラの補間が一致しません。");
                    transition.Apply(1.0f);
                    Check(skybox.material.GetFloat("_TacticalBlend") == (isAscending ? 1.0f : 0.0f),
                        "視点移行終了時の背景が不正です。");
                    transition.Apply(0.3f);
                    transition.Restore();
                    Check(skybox.material.GetFloat("_TacticalBlend") == 0.0f &&
                        micro.UnitCamera.transform.localPosition == originalPosition &&
                        micro.UnitCamera.transform.localRotation == originalRotation &&
                        micro.UnitCamera.farClipPlane == originalFarClip,
                        "中断後にカメラと背景が復元されません。");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(unitObject);
            }
        }

        /// <summary>
        /// 外部シーンの描画と分離した検証用カメラを生成します。
        /// </summary>
        private static Camera CreateCamera(Scene scene, string name)
        {
            var cameraObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.fieldOfView = 70.0f;
            return camera;
        }

        /// <summary>
        /// カメラの背景描画をPNGへ保存し、空画像やShaderエラーを検出します。
        /// </summary>
        private static void SaveCamera(Camera camera, string name, int width, int height)
        {
            var output = new RenderTexture(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;

            try
            {
                output.Create();
                camera.targetTexture = output;
                camera.aspect = (float)width / height;
                camera.Render();
                RenderTexture.active = output;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                Color32[] pixels = image.GetPixels32();
                Check(Array.Exists(pixels, pixel => pixel.b > 8), $"背景描画が空です: {name}");
                Check(!Array.Exists(pixels, pixel => pixel.r > 240 && pixel.b > 240 && pixel.g < 10),
                    $"Shaderエラー色が含まれています: {name}");
                File.WriteAllBytes(Path.Combine(k_OutputDirectory, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        /// <summary>
        /// Shaderのコンパイルエラーを検出します。
        /// </summary>
        private static void ValidateShader(Shader shader)
        {
            Check(shader != null && shader.isSupported, "Shaderが対応していません。");

            foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
            {
                Check(message.severity != ShaderCompilerMessageSeverity.Error, message.message);
            }
        }

        /// <summary>
        /// 条件を満たさない場合は検証を終了します。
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
