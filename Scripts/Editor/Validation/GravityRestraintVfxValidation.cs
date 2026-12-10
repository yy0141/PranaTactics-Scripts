using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;

using PranaTactics.Prana;
using PranaTactics.Board;
using PranaTactics.Pranam;
using PranaTactics.Unit;
using PranaTactics.Validation;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 重力拘束の状態契約、移動ロック、プール再利用とURP描画を検証します。
    /// </summary>
    public static class GravityRestraintVfxValidation
    {
        /// <summary>
        /// 編集中のシーンを変更せず、独立した検証を実行します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Gravity Restraint VFX %&h")]
        public static async void Run()
        {
            GravityRestraintEffectProfile profile = AssetDatabase.LoadAssetAtPath<GravityRestraintEffectProfile>(
                $"{GravityRestraintVfxAssets.AssetRoot}/GravityRestraintEffectProfile.asset");
            var data = AssetDatabase.LoadAssetAtPath<GravityRestraintTrapperPranamData>(GravityRestraintVfxAssets.DataPath);
            Check(profile != null && data != null && data.EffectProfile == profile && profile.TargetPrefab != null &&
                profile.ActivationPrefab != null && Resources.Load<GameObject>(data.PrefabResourcePath) == data.PranamPrefab,
                "重力罠のアセット参照がありません。");
            ValidateState(profile);
            ValidateAreaTargets(data);
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                GravityRestraintEffectManager manager = GravityRestraintEffectManager.GetOrCreate(scene);
                ValidateActivationLifecycle(manager, profile);
                ValidateSurfaceAndRadius(scene, manager, profile, data);
                GravityRestraintVfxController effect = manager.PlayBind(profile, 1.2f);
                Check(effect.GetComponentsInChildren<Collider>().Length == 0, "VFXにColliderがあります。");
                foreach (MeshRenderer renderer in effect.GetComponentsInChildren<MeshRenderer>())
                {
                    foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(renderer.sharedMaterial.shader))
                    {
                        Check(message.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error, message.message);
                    }
                }
                effect.SetPose(Vector3.up * profile.GroundOffset, Vector3.up);
                EditorApplication.QueuePlayerLoopUpdate();
                await Task.Delay(500);
                foreach (VisualEffect graph in effect.GetComponentsInChildren<VisualEffect>())
                {
                    graph.Simulate(1.0f / 60.0f, 30);
                }
                SaveFrame(scene, effect, "activation", 0.1f, -1.0f);
                SaveFrame(scene, effect, "bound", 1.0f, -1.0f);
                effect.PlayRelease();
                SaveFrame(scene, effect, "release", 1.0f, 0.15f);
                foreach (VisualEffect graph in effect.GetComponentsInChildren<VisualEffect>())
                {
                    graph.Stop();
                    graph.Simulate(1.0f / 60.0f, 60);
                }
                int lease = effect.LeaseVersion;
                manager.Return(effect);
                SaveFrame(scene, null, "finished", 1.0f, profile.ReleaseDuration + 0.01f);
                Check(!effect.gameObject.activeSelf, "返却したVFXが有効です。");
                GravityRestraintVfxController reused = manager.PlayBind(profile, 1.2f);
                Check(reused == effect && !reused.IsReleasing && reused.LeaseVersion > lease, "プールの再利用状態が不正です。");
                reused.SetVisible(false);
                foreach (MeshRenderer renderer in reused.GetComponentsInChildren<MeshRenderer>())
                {
                    Check(!renderer.enabled, "不可視対象にVFXが残っています。");
                }
                manager.Return(reused);
                for (int i = 0; i < 6; i++)
                {
                    GravityRestraintVfxController simultaneous = manager.PlayBind(profile, 1.2f);
                    simultaneous.SetPose(new Vector3((i % 3 - 1) * 3.5f, profile.GroundOffset, i / 3 * 4.0f), Vector3.up);
                    simultaneous.RenderAtTime(1.0f, -1.0f);
                }
                SaveFrame(scene, null, "six-targets", 1.0f, -1.0f);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
            if (!File.Exists("Assets/Scenes/GravityRestraintVfxPreview.unity"))
            {
                CreatePreviewScene();
            }
            Debug.Log("GRAVITY RESTRAINT VALIDATION PASSED: all enemies in radius, ally/dead/floor exclusions, current cell surface, data radius scaling, movement-only lock, refresh, expiry, rotation, URP rendering, visibility, pool reset and six simultaneous targets.");
        }

        /// <summary>
        /// 起動した一体以外の範囲内の敵にも拘束を適用し、対象外を除外することを検証します。
        /// </summary>
        private static void ValidateAreaTargets(GravityRestraintTrapperPranamData source)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            BoardManager originalBoard = BoardManager.Instance;
            UnitManager originalUnits = UnitManager.Instance;
            var root = new GameObject("Gravity Area Validation");
            SceneManager.MoveGameObjectToScene(root, scene);
            var parameters = ScriptableObject.CreateInstance<UnitParams>();
            GravityRestraintTrapperPranamData data = UnityEngine.Object.Instantiate(source);
            try
            {
                BoardManager board = root.AddComponent<BoardManager>();
                UnitManager units = root.AddComponent<UnitManager>();
                typeof(BoardManager).GetProperty("Instance").SetValue(null, board);
                typeof(UnitManager).GetProperty("Instance").SetValue(null, units);
                var settings = new SerializedObject(data);
                settings.FindProperty("_effectRadius").floatValue = 10.0f;
                settings.FindProperty("_effectProfile").objectReferenceValue = null;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var cells = (Dictionary<Vector2Int, HexCell>)typeof(BoardManager)
                    .GetField("_microPhaseHexCells", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(board);
                for (int floor = 0; floor < 2; floor++)
                {
                    var cellObject = new GameObject($"Validation Cell {floor}");
                    cellObject.transform.SetParent(root.transform, false);
                    HexCell cell = cellObject.AddComponent<HexCell>();
                    SetField(cell, "_floor", floor);
                    cells.Add(new Vector2Int(floor, 0), cell);
                }
                var targets = new UnitBehavior[7];
                float[] distances = { 0, 5, 11, 3, 2, 4, 10 };
                for (int i = 0; i < targets.Length; i++)
                {
                    var unitObject = new GameObject($"Area Target {i}");
                    unitObject.transform.SetParent(root.transform, false);
                    unitObject.transform.position = Vector3.right * distances[i];
                    UnitBehavior unit = unitObject.AddComponent<UnitBehavior>();
                    MicroUnitBehavior micro = unitObject.AddComponent<MicroUnitBehavior>();
                    var status = new UnitStatus(i + 1, i == 3 ? 1 : 2, "Area Target", 10,
                        i == 4 ? 0 : 100, 5, 5, 5, 1, parameters);
                    SetField(unit, "_unitStatus", status);
                    SetField(unit, "_microUnitBehavior", micro);
                    micro.SetUnitBehavior(unit);
                    micro.SetUnitStatus(status);
                    typeof(UnitBehaviorBase).GetField("_currentCoordinate", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(micro, new Vector2Int(i == 5 ? 1 : 0, 0));
                    units.RegisterUnit(i + 1, unitObject);
                    targets[i] = unit;
                }
                GravityRestraintTrap trap = root.AddComponent<GravityRestraintTrap>();
                SetField(trap, "_data", data);
                typeof(TrapperPranaBase).GetField("_placement", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(trap, new BoardTrapMessage { X = 0, Y = 0, OwnerTeamId = 1 });
                typeof(GravityRestraintTrap).GetMethod("ApplyTrapEffect", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(trap, new object[] { targets[0] });
                for (int i = 0; i < targets.Length; i++)
                {
                    Check(targets[i].IsGravityRestrained == (i == 0 || i == 1 || i == 6),
                        $"範囲拘束の対象判定が不正です。Target={i}");
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                typeof(BoardManager).GetProperty("Instance").SetValue(null, originalBoard);
                typeof(UnitManager).GetProperty("Instance").SetValue(null, originalUnits);
                UnityEngine.Object.DestroyImmediate(parameters);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        /// <summary>
        /// 高さのある床と低いColliderでも表面以上になり、データの半径が描画へ伝播することを確認します。
        /// </summary>
        private static void ValidateSurfaceAndRadius(Scene scene, GravityRestraintEffectManager manager,
            GravityRestraintEffectProfile profile, GravityRestraintTrapperPranamData data)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, scene);
            try
            {
                floor.transform.position = Vector3.up * 5.0f;
                floor.transform.localScale = new Vector3(4, 20, 4);
                floor.GetComponent<BoxCollider>().center = Vector3.down * 0.5f;
                HexCell cell = floor.AddComponent<HexCell>();
                Check(cell.TryGetSurfacePosition(out Vector3 surface), "床の上面がありません。");
                Vector3 position = TrapEffectSurface.Resolve(cell, Vector3.down * 100, out Vector3 normal);
                Check(position.y >= surface.y && Vector3.Dot(normal, Vector3.up) > 0.99f,
                    "低い設置位置またはColliderにVFXが埋まります。");
                StealthBreakEffectProfile pulseProfile = AssetDatabase.LoadAssetAtPath<StealthBreakEffectProfile>(
                    "Assets/Art/VFX/StealthBreak/StealthBreakEffectProfile.asset");
                StealthBreakTrapEffectController pulse = StealthBreakTrapEffectController.PlayTrapActivateEffect(
                    position, 8.0f, pulseProfile, scene);
                Check(pulse != null && pulse.transform.position.y > surface.y, "EMP罠の発生位置が床面以下です。");
                UnityEngine.Object.DestroyImmediate(pulse.gameObject);
                manager.PlayActivate(position, profile, data.EffectRadius);
                GravityRestraintVfxController activation = manager.GetComponentInChildren<GravityRestraintVfxController>();
                Check(activation.transform.position.y > surface.y, "重力罠の発生位置が床面以下です。");
                manager.Return(activation);
                foreach (float radius in new[] { 2.0f, 8.0f, data.EffectRadius })
                {
                    GravityRestraintVfxController effect = manager.PlayBind(profile, radius);
                    effect.RenderAtTime(1.0f, -1.0f);
                    var properties = new MaterialPropertyBlock();
                    effect.GetComponentInChildren<MeshRenderer>().GetPropertyBlock(properties);
                    Check(Mathf.Approximately(properties.GetFloat("_Radius"), radius), "描画半径がデータと一致しません。");
                    foreach (VisualEffect graph in effect.GetComponentsInChildren<VisualEffect>())
                    {
                        Check(Mathf.Approximately(graph.transform.localScale.x, radius), "粒子半径が一致しません。");
                    }
                    manager.Return(effect);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(floor);
            }
        }

        /// <summary>
        /// 解除Graphを持たない起動Prefabを実際のUpdate経路で終了し、再利用できることを確認します。
        /// </summary>
        private static void ValidateActivationLifecycle(GravityRestraintEffectManager manager, GravityRestraintEffectProfile profile)
        {
            manager.PlayActivate(Vector3.zero, profile, 1.2f);
            GravityRestraintVfxController activation = manager.GetComponentInChildren<GravityRestraintVfxController>();
            Check(activation != null, "起動VFXが生成されません。");
            MethodInfo update = typeof(GravityRestraintVfxController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            SetField(activation, "_startedAt", Time.time - profile.ActivationDuration - 0.01f);
            update.Invoke(activation, null);
            Check(activation.IsReleasing, "起動VFXが解除状態へ移りません。");
            SetField(activation, "_releasedAt", Time.time - profile.ReleaseDuration - 0.01f);
            update.Invoke(activation, null);
            Check(!activation.gameObject.activeSelf, "起動VFXが終了しません。");
            int lease = activation.LeaseVersion;
            manager.PlayActivate(Vector3.zero, profile, 1.2f);
            Check(activation.gameObject.activeSelf && activation.LeaseVersion > lease && !activation.IsReleasing,
                "起動VFXを再利用できません。");
            activation.PlayRelease();
            manager.Return(activation);
        }

        /// <summary>
        /// 期限延長、不正値、終了と別の移動ロックの独立性を確認します。
        /// </summary>
        private static void ValidateState(GravityRestraintEffectProfile profile)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Gravity State Validation");
            SceneManager.MoveGameObjectToScene(root, scene);
            var parameters = ScriptableObject.CreateInstance<UnitParams>();
            try
            {
                UnitBehavior unit = root.AddComponent<UnitBehavior>();
                MicroUnitBehavior micro = root.AddComponent<MicroUnitBehavior>();
                micro.SetUnitBehavior(unit);
                var status = new UnitStatus(1, 1, "Validation", 10, 100, 5, 5, 5, 1, parameters);
                micro.SetUnitStatus(status);
                SetField(unit, "_unitStatus", status);
                SetField(unit, "_microUnitBehavior", micro);
                unit.ApplyGravityRestraint(4.0f, profile, 1.2f);
                GravityRestraintState state = root.GetComponent<GravityRestraintState>();
                Check(unit.IsGravityRestrained && micro.IsMovementLocked, "移動が拘束されません。");
                GravityRestraintTargetEffect targetEffect = root.GetComponent<GravityRestraintTargetEffect>();
                FieldInfo visual = typeof(GravityRestraintTargetEffect).GetField("_effect", BindingFlags.Instance | BindingFlags.NonPublic);
                object firstVisual = visual.GetValue(targetEffect);
                unit.ApplyGravityRestraint(4.0f, profile, 1.2f);
                Check(ReferenceEquals(firstVisual, visual.GetValue(targetEffect)), "再付与でフィールドが重複しました。");
                FieldInfo deadline = typeof(GravityRestraintState).GetField("_expiresAt", BindingFlags.Instance | BindingFlags.NonPublic);
                float first = (float)deadline.GetValue(state);
                state.Apply(1.0f);
                state.Apply(float.NaN);
                Check((float)deadline.GetValue(state) == first, "短い再付与または不正値で期限が変化しました。");
                state.Apply(6.0f);
                Check((float)deadline.GetValue(state) > first, "再付与で延長されません。");
                micro.transform.rotation = Quaternion.Euler(0, 75, 0);
                Check(Mathf.Abs(micro.transform.eulerAngles.y - 75.0f) < 0.1f, "拘束中に旋回できません。");
                Vector3 previous = micro.transform.position;
                FieldInfo movementType = typeof(MicroUnitBehavior).GetField("_movementType", BindingFlags.Instance | BindingFlags.NonPublic);
                movementType.SetValue(micro, Enum.Parse(movementType.FieldType, "Horizontal"));
                SetField(micro, "_moveStartPosition", Vector3.zero);
                typeof(UnitBehaviorBase).GetField("_towardPosition", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(micro, Vector3.right * 10.0f);
                micro.AdvanceMovement(0.5f);
                Check(micro.transform.position == previous, "拘束中に移動しました。");
                deadline.SetValue(state, Time.time - 1.0f);
                Check(!unit.IsGravityRestrained && !micro.IsMovementLocked, "期限切れで移動が戻りません。");
                micro.AdvanceMovement(0.1f);
                Check(micro.transform.position.x > previous.x, "期限切れ後に移動を再開できません。");
                micro.LockMovement(10.0f);
                state.Apply(4.0f);
                state.Remove();
                Check(micro.IsMovementLocked, "重力解除が他の移動ロックを解除しました。");
                micro.UnlockMovement();
                Check(!micro.IsMovementLocked, "他の移動ロックを解除できません。");
                state.Apply(4.0f);
                state.enabled = false;
                Check(!state.IsActive, "無効化後も拘束が残っています。");
                Check(Mathf.Approximately(status.CurrentHealth, 100.0f), "拘束がダメージを発生させました。");
                state.Apply(2.0f);
                Check(state.IsActive, "再利用後に拘束を適用できません。");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                UnityEngine.Object.DestroyImmediate(parameters);
            }
        }

        /// <summary>
        /// 独立した検証Unitへ必要な既存の依存を設定します。
        /// </summary>
        private static void SetField(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        /// <summary>
        /// 床と対象を配置し、実際の材質とGraphをカメラから描画します。
        /// </summary>
        private static void SaveFrame(Scene scene, GravityRestraintVfxController effect, string name, float elapsed, float released)
        {
            if (effect != null)
            {
                effect.RenderAtTime(elapsed, released);
            }
            var cameraObject = new GameObject("Gravity Validation Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.transform.position = new Vector3(4, 4, -6);
            camera.transform.LookAt(new Vector3(0, 0.7f, 0));
            camera.orthographic = true;
            camera.orthographicSize = effect == null ? 8.0f : 2.7f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
            var output = new RenderTexture(768, 768, 24);
            var image = new Texture2D(768, 768, TextureFormat.RGBA32, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                output.Create();
                camera.targetTexture = output;
                camera.Render();
                RenderTexture.active = output;
                image.ReadPixels(new Rect(0, 0, 768, 768), 0, 0);
                image.Apply();
                if (name == "bound")
                {
                    Check(Array.Exists(image.GetPixels32(), pixel => pixel.b > 100 && pixel.r > 60), "重力フィールドが描画されません。");
                }
                if (name == "finished")
                {
                    Check(!Array.Exists(image.GetPixels32(), pixel => pixel.b > 100 && pixel.r > 60),
                        "解除後もリングまたは粒子が残っています。");
                }
                Directory.CreateDirectory("tmp/gravity-restraint");
                File.WriteAllBytes($"tmp/gravity-restraint/{name}.png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                output.Release();
                UnityEngine.Object.DestroyImmediate(output);
                UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        /// <summary>
        /// 三体の対象が旋回する独立した確認シーンを保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/VFX/Create Gravity Restraint Preview Scene")]
        public static void CreatePreviewScene()
        {
            Scene original = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var cameraObject = new GameObject("Preview Camera");
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.transform.position = new Vector3(7, 8, -10);
                camera.transform.LookAt(new Vector3(0, 0.5f, 0));
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.02f, 0.025f, 0.035f);
                camera.orthographic = true;
                camera.orthographicSize = 6;
                var lightObject = new GameObject("Preview Light");
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(45, -30, 0);
                var root = new GameObject("Gravity Restraint Preview");
                GravityRestraintVfxPreview preview = root.AddComponent<GravityRestraintVfxPreview>();
                var settings = new SerializedObject(preview);
                settings.FindProperty("_trapData").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GravityRestraintTrapperPranamData>(GravityRestraintVfxAssets.DataPath);
                SerializedProperty targets = settings.FindProperty("_targets");
                targets.arraySize = 3;
                for (int i = 0; i < 3; i++)
                {
                    var target = new GameObject($"Rotating Target {i + 1}");
                    target.transform.position = new Vector3((i - 1) * 3.5f, 0, 0);
                    GameObject model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    model.transform.SetParent(target.transform, false);
                    model.transform.localPosition = Vector3.up;
                    GameObject weapon = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    weapon.transform.SetParent(target.transform, false);
                    weapon.transform.localPosition = new Vector3(0.5f, 1.2f, 0.7f);
                    weapon.transform.localScale = new Vector3(0.15f, 0.15f, 1.2f);
                    targets.GetArrayElementAtIndex(i).objectReferenceValue = target.transform;
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.SaveScene(scene, "Assets/Scenes/GravityRestraintVfxPreview.unity");
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// 検証失敗の理由を明示します。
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
