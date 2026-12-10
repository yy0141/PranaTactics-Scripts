using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Board;
using PranaTactics.Capture;
using PranaTactics.Controls;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Capture
{
    /// <summary>
    /// 実際の撮影シーンで全兵装の生成と特殊兵装の動作を検証します。
    /// </summary>
    public static class PranamCaptureValidation
    {
        /// <summary>
        /// 検証前のEditor設定と終了状態です。
        /// </summary>
        private static bool s_originalOptionsEnabled;
        private static EnterPlayModeOptions s_originalOptions;
        private static int s_exitCode;

        /// <summary>
        /// バッチモードまたはメニューから実シーンの検証を開始します。
        /// </summary>
        [MenuItem("Tools/Pranam Capture/Validate Scene")]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Playを停止してから検証してください。");
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            s_originalOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            s_originalOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.OpenScene(PranamCaptureTools.ScenePath);
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// Play開始後に検証し、終了時にEditor設定を必ず復元します。
        /// </summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                ValidateAsync();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                EditorSettings.enterPlayModeOptionsEnabled = s_originalOptionsEnabled;
                EditorSettings.enterPlayModeOptions = s_originalOptions;
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(s_exitCode);
                }
            }
        }

        /// <summary>
        /// 全兵装の装備差し替え、視点と操作の独立、罠の本来の発動を確認します。
        /// </summary>
        private static async void ValidateAsync()
        {
            s_exitCode = 1;
            try
            {
                PranamCaptureScene scene = UnityEngine.Object.FindAnyObjectByType<PranamCaptureScene>();
                await WaitAsync(() => Read<bool>(scene, "_ready") && !Read<bool>(scene, "_busy"), 90.0f, "シーン準備");
                Check(Read<string>(scene, "_status").StartsWith("Ready:"), Read<string>(scene, "_status"));
                object selection = Read<object>(scene, "_selection");
                IReadOnlyList<PranamData> weapons = (IReadOnlyList<PranamData>)selection.GetType().GetProperty("Weapons").GetValue(selection);
                Write(scene, "_showSetup", false);
                for (int i = 0; i < weapons.Count; i++)
                {
                    selection.GetType().GetProperty("WeaponIndex").SetValue(selection, i);
                    await (Awaitable)Invoke(scene, "ResetTrialAsync");
                    Check(Read<string>(scene, "_status").StartsWith("Ready:"), weapons[i].name + ": " + Read<string>(scene, "_status"));
                    UnitBehavior attacker = Read<UnitBehavior>(scene, "_attacker");
                    UnitBehavior enemy = Read<UnitBehavior>(scene, "_enemy");
                    Check(attacker != null && enemy != null && UnitManager.Instance.ControlledUnitId == 0, "操作対象は攻撃者");
                    ValidateStageDesign(scene, weapons[i]);
                    ValidateUnusedRanges(attacker);
                    ValidateUnusedRanges(enemy);
                    if (weapons[i] is AttackerPranamData || weapons[i] is ShooterPranamData || weapons[i] is GunnerPranamData || weapons[i] is SniperPranamData)
                    {
                        Check(attacker.GetComponent<UnitPranamLoadout>().CreatePranamLists()[0][0] == weapons[i], "選択兵装の装備");
                    }

                    object rig = Read<object>(scene, "_camera");
                    if (weapons[i] is HopperPranamData)
                    {
                        await PrepareHopperRouteAsync(attacker);
                    }
                    await Awaitable.NextFrameAsync();
                    Camera captureCamera = (Camera)rig.GetType().GetProperty("Camera").GetValue(rig);
                    Skybox captureSkybox = captureCamera.GetComponent<Skybox>();
                    string skyboxPath = weapons[i] is HopperPranamData
                        ? "Rendering/Skyboxes/TacticalOverview" : "Rendering/Skyboxes/NeighborhoodDaylight";
                    Check(captureCamera.clearFlags == CameraClearFlags.Skybox && captureSkybox != null &&
                        captureSkybox.material == Resources.Load<Material>(skyboxPath),
                        "撮影カメラが現在のフェイズと同じスカイボックスを使用");
                    rig.GetType().GetProperty("IsEnemyView").SetValue(rig, true);
                    if (weapons[i] is not AcceleratePranamData)
                    {
                        Invoke(scene, "StartSequence");
                        Check(Read<bool>(scene, "_started"), "演出開始");
                    }
                    if (weapons[i] is DefencePranamData)
                    {
                        await WaitAsync(() => enemy.GetComponentsInChildren<PranaTactics.Prana.ShieldPranaBase>(true).Length > 0,
                            8.0f, "敵のシールド生成");
                    }
                    if (weapons[i] is TrapperPranamData)
                    {
                        await ValidateTrapAsync(weapons[i], enemy);
                    }
                    else if (weapons[i] is DecoyPranamData decoyData)
                    {
                        await ValidateDecoyAsync(scene, attacker, enemy, decoyData);
                    }
                    else if (weapons[i] is EnhancedRadarPranamData radarData)
                    {
                        await ValidateRadarAsync(scene, attacker, enemy, radarData);
                    }
                    else if (weapons[i] is HopperPranamData hopperData)
                    {
                        Check(attacker.MaximumClimbStep == hopperData.MaximumClimbStep,
                            "ホッパーは装備のみで登坂上限を変更する");
                        Check(attacker.TacticalMapUnitBehavior.GetComponentInChildren<Hopper>(true) != null,
                            "撮影の攻撃者にパッシブ兵装を装備する");
                        Check(MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro,
                            "F8で指定済み経路を保ってミクロへ移行する");
                        await WaitAsync(() => attacker.MicroUnitBehavior.GetCurrentCoordinate() == new Vector2Int(13, 54),
                            40.0f, "マクロで指定した建物への経路をミクロで実行する");
                        Check(BoardManager.Instance.GetMicroPhaseHexCell(13, 54).GetFloor() == 4,
                            "高さ3の建物を経由して高さ4へ移動する");
                    }
                    else if (weapons[i] is AcceleratePranamData accelerateData)
                    {
                        await ValidateAccelerateAsync(scene, attacker, accelerateData);
                    }
                    else if (weapons[i].WeaponAiDefinitionId == AiWeaponIds.Obscura)
                    {
                        await WaitAsync(() => enemy.IsStealthActive, 4.0f, "敵のオブスクラ使用");
                        rig.GetType().GetProperty("IsEnemyView").SetValue(rig, false);
                        try
                        {
                            await ValidateObscuraMapAsync(attacker, enemy);
                        }
                        finally
                        {
                            rig.GetType().GetProperty("IsEnemyView").SetValue(rig, true);
                        }
                    }
                    else
                    {
                        foreach (Renderer renderer in enemy.MicroUnitBehavior.GetModel().GetComponentsInChildren<Renderer>(true))
                        {
                            Check(!renderer.forceRenderingOff, "描画外では敵の身体を視認判定から消さない");
                        }
                        attacker.MicroUnitBehavior.SetUnitInput(new HoldInput());
                        await WaitAsync(() => !float.IsNegativeInfinity(attacker.LastAttackTime), 12.0f, weapons[i].name + "の通常攻撃");
                    }

                    await Awaitable.NextFrameAsync();
                    await Awaitable.NextFrameAsync();
                    Check(UnitManager.Instance.ControlledUnitId == 0, "視点変更後も攻撃者を維持");
                    if (weapons[i] is TrapperPranamData || weapons[i].WeaponAiDefinitionId == AiWeaponIds.Arcus)
                    {
                        SaveFrame(weapons[i].name);
                    }

                    Debug.Log("CAPTURE PASS: " + weapons[i].name);
                }

                Debug.Log("PRANAM CAPTURE VALIDATION PASSED: " + weapons.Count + " weapons");
                s_exitCode = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                Time.timeScale = 1.0f;
                EditorApplication.isPlaying = false;
            }
        }

        /// <summary>
        /// 実戦と共有するマテリアルと、実際の建物を投影したマップ表示を確認します。
        /// </summary>
        private static void ValidateStageDesign(PranamCaptureScene scene, PranamData weapon)
        {
            MeshRenderer field = Read<MeshRenderer>(scene, "_fieldRenderer");
            Check(field != null && field.sharedMaterial == AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Art/Materials/Board/Road.mat"), "撮影の地面は通常ゲームと同じ道路マテリアル");
            object stage = Read<object>(scene, "_stage");
            GameObject mapSource = Read<GameObject>(stage, "_mapSource");
            Check(mapSource != null, "実際の地形を使うマップの投影元を生成");
            foreach (MeshRenderer renderer in mapSource.GetComponentsInChildren<MeshRenderer>(true))
            {
                Check(!renderer.enabled && renderer.GetComponent<Collider>() == null,
                    "投影元の立体表示とコライダーをマップへ残さない");
            }
            int expectedBuildings = weapon is HopperPranamData ? 2 : 0;
            Check(Read<MacroBoardPresentation>(BoardManager.Instance, "_macroPresentation").HeightLabelCount == expectedBuildings &&
                Read<MacroBoardPresentation>(BoardManager.Instance, "_mapPresentation").HeightLabelCount == expectedBuildings,
                "マクロとミニマップ・全体マップで同じ建物単位の輪郭を使用");
            if (expectedBuildings > 0)
            {
                Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Board/Build.mat");
                foreach (MeshRenderer renderer in Read<GameObject>(stage, "_buildings").GetComponentsInChildren<MeshRenderer>())
                {
                    Check(renderer.sharedMaterial == material, "建物は通常ゲームのBuildマテリアルを共有");
                }
            }
        }

        /// <summary>
        /// 通常の経路探索が完了してから一度だけ追加し、高さ3を経由する建物への経路を確認します。
        /// </summary>
        private static async Awaitable PrepareHopperRouteAsync(UnitBehavior attacker)
        {
            Check(MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Macro, "ホッパーはマクロの経路指定から開始");
            MacroUnitBehavior macro = attacker.MacroUnitBehavior;
            Vector3 roofPosition = BoardManager.Instance.GetMicroPhaseHexCellPosition(19, 58);
            Check(Physics.Raycast(roofPosition + Vector3.up * 1000.0f, Vector3.down, out RaycastHit roofHit,
                    2000.0f, LayerMask.GetMask("Wall"), QueryTriggerInteraction.Ignore) &&
                Mathf.Abs(roofHit.point.y - BoardManager.Instance.GetMicroPhaseHexCellScale(19, 58).y * 0.5f) < 0.1f,
                "マクロの段数に対応する屋上の実体とWall当たり判定を生成");
            await WaitAsync(() => macro.CanEditPath && Read<MacroRouteSearch>(macro, "_routeSearch")?.IsComplete == true,
                15.0f, "マクロ経路探索の完了");
            Check(macro.TryAppendRoute(new Vector2Int(13, 54)), "通常の経路編集APIで建物への経路を追加");
            await WaitAsync(() => macro.CanEditPath && attacker.Status.MigrationPath.Count > 0,
                20.0f, "マクロの経路追加アニメーションが完了");
            bool crossesThirdFloor = false;
            int previousFloor = 0;
            foreach (Vector2Int cell in attacker.Status.MigrationPath)
            {
                int floor = BoardManager.Instance.GetMicroPhaseHexCell(cell.x, cell.y).GetFloor();
                Check(floor - previousFloor <= attacker.MaximumClimbStep, "各移動の登坂上限を維持");
                crossesThirdFloor |= floor == 3;
                previousFloor = floor;
            }
            Check(crossesThirdFloor && previousFloor == 4, "高さ3を経由して高さ4へ至る経路を保持");
        }

        /// <summary>
        /// 加速のコスト、発動時の非硬直、終了後と切り替え時の硬直を確認します。
        /// </summary>
        private static async Awaitable ValidateAccelerateAsync(PranamCaptureScene scene, UnitBehavior attacker,
            AcceleratePranamData data)
        {
            BoardAccelerationManager acceleration = BoardManager.Instance.Acceleration;
            Accelerate weapon = attacker.TacticalMapUnitBehavior.GetComponentInChildren<Accelerate>(true);
            float health = attacker.Status.CurrentHealth;
            int proactiveness = attacker.Status.Proactiveness;
            try
            {
                Vector3 start = attacker.MicroUnitBehavior.transform.position;
                Invoke(scene, "StartSequence");
                Check(Read<bool>(scene, "_started") && attacker.Status.MigrationPath.Count > 0,
                    "F8で加速と平地コースの走行を開始");
                await WaitAsync(() => acceleration.IsActive(attacker.PlayerId), 1.0f, "通常入力でアクセラレート発動");
                attacker.MicroUnitBehavior.SetUnitInput(Read<IUnitInput>(scene, "_playerInput"));
                Check(attacker.Status.CurrentHealth == health - data.PranaCost &&
                    attacker.Status.Proactiveness == proactiveness - data.ActionPointCost, "発動コストを1回だけ消費");
                Check(!attacker.MicroUnitBehavior.IsMovementLocked, "発動時には硬直しない");
                float activeSpeed = acceleration.ResolveMovementSpeed(attacker.PlayerId, 20.0f, 20.0f, 1.0f,
                    out float activeJumpMultiplier);
                float expectedJumpMultiplier = Mathf.Clamp(data.GroundMoveSpeed / 20.0f, 1.0f, data.MaximumJumpSpeedMultiplier);
                Check(Mathf.Approximately(activeSpeed, data.GroundMoveSpeed) &&
                    Mathf.Approximately(activeJumpMultiplier, expectedJumpMultiplier), "継続中にデータの速度とジャンプ倍率の上限を適用");
                await WaitAsync(() => !acceleration.IsActive(attacker.PlayerId), data.Duration + 1.0f, "効果時間で終了");
                Check(Vector3.Distance(start, attacker.MicroUnitBehavior.transform.position) > 1.0f &&
                    !attacker.MicroUnitBehavior.IsAirborne, "平地コースを接地したまま走行する");
                float expiredSpeed = acceleration.ResolveMovementSpeed(attacker.PlayerId, 20.0f, 20.0f, 1.0f,
                    out float expiredJumpMultiplier);
                Check(attacker.MicroUnitBehavior.IsMovementLocked && expiredSpeed == 20.0f &&
                    expiredJumpMultiplier == 1.0f, "効果終了後に硬直し、基本速度へ戻る");
                await WaitAsync(() => weapon.CanActivate(), data.RecoveryTime + 1.0f, "終了後の硬直を解除");
                weapon.UsePranam();
                await WaitAsync(() => acceleration.IsActive(attacker.PlayerId), 1.0f, "再発動");
                weapon.gameObject.SetActive(false);
                Check(!acceleration.IsActive(attacker.PlayerId) && attacker.MicroUnitBehavior.IsMovementLocked,
                    "兵装を切り替えた瞬間に効果を終了し硬直を適用");
            }
            finally
            {
                attacker.MicroUnitBehavior.SetUnitInput(Read<IUnitInput>(scene, "_playerInput"));
                weapon.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 通常入力でレーダーを発動し、直接視認なしのマップ公開と終了時の解除を確認します。
        /// </summary>
        private static async Awaitable ValidateRadarAsync(PranamCaptureScene scene, UnitBehavior attacker,
            UnitBehavior enemy, EnhancedRadarPranamData data)
        {
            BoardRadarManager manager = BoardManager.Instance.Radars;
            VisionSensor sensor = attacker.MicroUnitBehavior.GetComponentInChildren<VisionSensor>(true);
            bool originalEnabled = sensor.enabled;
            float health = attacker.Status.CurrentHealth;
            int proactiveness = attacker.Status.Proactiveness;
            Vector2Int originalCell = enemy.MicroUnitBehavior.GetCurrentCoordinate();
            try
            {
                sensor.enabled = false;
                enemy.ApplySwitchStealth(enemy.TeamId, true);
                attacker.MicroUnitBehavior.SetUnitInput(new HoldInput());
                await WaitAsync(() => manager.IsActive(attacker.PlayerId), 2.0f, "通常入力から強化レーダー発動");
                attacker.MicroUnitBehavior.SetUnitInput(Read<IUnitInput>(scene, "_playerInput"));
                Check(attacker.Status.CurrentHealth == health - data.PranaCost &&
                    attacker.Status.Proactiveness == proactiveness - data.ActionPointCost, "レーダーのコストを1回だけ消費");
                Check(attacker.MicroUnitBehavior.IsMovementLocked, "発動時から硬直");
                Check(enemy.IsStealthActive && enemy.IsMapRevealedToTeam(attacker.TeamId) &&
                    !UnitManager.Instance.IsUnitVisibleToTeam(attacker.TeamId, enemy.PlayerId),
                    "直接視認せずステルスの敵をマップへ公開");
                enemy.RefreshStealthPresentation();
                Check(enemy.MicroUnitBehavior.Model.layer == LayerMask.NameToLayer("Stealth") &&
                    enemy.TacticalMapUnitBehavior.Model.layer == LayerMask.NameToLayer("Unit"),
                    "実体のステルスを解除せずマップだけを公開");
                Check(!manager.IsRevealedToTeam(enemy.TeamId, attacker), "敵チームへ索敵情報を渡さない");
                Vector3 center = attacker.MicroUnitBehavior.transform.position;
                bool movedOutside = false;
                for (int y = 0; y <= 72 && !movedOutside; y++)
                {
                    for (int x = 1; x <= 36; x++)
                    {
                        if (BoardManager.Instance.GetMicroPhaseHexCell(x, y) == null)
                        {
                            continue;
                        }
                        Vector3 delta = BoardManager.Instance.GetMicroPhaseHexCellPosition(x, y) - center;
                        if (delta.x * delta.x + delta.z * delta.z <= data.Radius * data.Radius)
                        {
                            continue;
                        }
                        enemy.ApplyTeleportMoveToCoordinate(x, y);
                        movedOutside = true;
                        break;
                    }
                }
                Check(movedOutside && !enemy.IsMapRevealedToTeam(attacker.TeamId), "範囲外へ出ると即座に索敵解除");
                enemy.ApplyTeleportMoveToCoordinate(originalCell.x, originalCell.y);
                Check(enemy.IsMapRevealedToTeam(attacker.TeamId), "効果中の再進入で再び検知");
                await WaitAsync(() => !manager.IsActive(attacker.PlayerId), data.Duration + 1.0f, "有効時間で索敵終了");
                Check(!enemy.IsMapRevealedToTeam(attacker.TeamId), "レーダー終了後に視認記憶を残さない");
            }
            finally
            {
                attacker.MicroUnitBehavior.SetUnitInput(Read<IUnitInput>(scene, "_playerInput"));
                sensor.enabled = originalEnabled;
                enemy.ApplySwitchStealth(enemy.TeamId, false);
            }
        }

        /// <summary>
        /// 通常入力でデコイを生成し、実Unitを増やさずチーム別に見破れることを確認します。
        /// </summary>
        private static async Awaitable ValidateDecoyAsync(PranamCaptureScene scene, UnitBehavior attacker,
            UnitBehavior enemy, DecoyPranamData data)
        {
            object stage = Read<object>(scene, "_stage");
            MethodInfo findTarget = stage.GetType().GetMethod("FindTargetCell");
            var observerCell = (Vector2Int)stage.GetType().GetProperty("TrapCell").GetValue(stage);
            Check((Vector2Int)findTarget.Invoke(stage, new object[] { data, 0.0f, 0.1f }) == observerCell &&
                (Vector2Int)findTarget.Invoke(stage, new object[] { data, 0.0f, 0.95f }) == observerCell,
                "射程のないデコイは距離倍率に依存せず固定の観察位置へ敵を配置");
            BoardDecoyManager manager = BoardManager.Instance.Decoys;
            var states = Read<System.Collections.IDictionary>(manager, "_states");
            float health = attacker.Status.CurrentHealth;
            int proactiveness = attacker.Status.Proactiveness;
            attacker.MicroUnitBehavior.SetUnitInput(new HoldInput());
            try
            {
                await WaitAsync(() => states.Count == 1, 4.0f, "通常の使用入力でデコイ生成");
            }
            finally
            {
                attacker.MicroUnitBehavior.SetUnitInput(Read<IUnitInput>(scene, "_playerInput"));
            }
            Check(attacker.Status.CurrentHealth == health - data.PranaCost &&
                attacker.Status.Proactiveness == proactiveness - data.ActionPointCost, "生成成功時にコストを1回だけ消費");
            int unitCount = 0;
            foreach (UnitBehavior unit in UnitManager.Instance.GetAllUnitBehaviors())
            {
                unitCount++;
            }
            Check(unitCount == 2, "デコイを実Unitとして登録しない");
            object firstState = null;
            foreach (object state in states.Values)
            {
                firstState = state;
            }
            var snapshot = (BoardDecoyMessage)firstState.GetType().GetProperty("Data").GetValue(firstState);
            BoardDecoyMessage roundTrip = JsonUtility.FromJson<BoardDecoyMessage>(JsonUtility.ToJson(snapshot));
            Check(roundTrip.Id == snapshot.Id && roundTrip.From == snapshot.From && roundTrip.BodySize == snapshot.BodySize,
                "移動位置と仮想身体サイズを通信JSONで復元できる");
            snapshot.To = snapshot.From;
            snapshot.TargetX = snapshot.X;
            snapshot.TargetY = snapshot.Y;
            snapshot.Elapsed = 0.0f;
            snapshot.Duration = 600.0f;
            Vector3 direction = snapshot.From - enemy.MicroUnitBehavior.transform.position;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            enemy.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(yaw + 180.0f);
            attacker.ApplyTeleportMoveToCoordinate(1, 0);
            VisionSensor sensor = enemy.MicroUnitBehavior.UnitCamera.GetComponent<VisionSensor>();
            Check(!sensor.CanSeeUnitAt(snapshot.From, snapshot.BodySize, snapshot.BodyCenterOffset), "背後にある仮想Unitを視認しない");
            object registry = Read<object>(manager, "_registry");
            MethodInfo visible = registry.GetType().GetMethod("IsVisible");
            enemy.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(yaw);
            Check(sensor.CanSeeUnitAt(snapshot.From, snapshot.BodySize, snapshot.BodyCenterOffset), "実体のない位置も仮想Unitの画角で視認判定");
            await WaitAsync(() => !(bool)visible.Invoke(registry, new object[] { snapshot.Id, enemy.TeamId }),
                3.0f, "視認した敵チームだけがデコイを見破る");
            Check((bool)visible.Invoke(registry, new object[] { snapshot.Id, attacker.TeamId }), "味方のデコイ表示は維持");
        }

        /// <summary>
        /// 空スロットと扇形を使わない兵装にPrefabの範囲メッシュが残らないことを確認します。
        /// </summary>
        private static void ValidateUnusedRanges(UnitBehavior unit)
        {
            Transform[] roots =
            {
                unit.TacticalMapUnitBehavior.GetMainPranamTransform(),
                unit.TacticalMapUnitBehavior.GetSubPranamTransform()
            };
            foreach (Transform root in roots)
            {
                foreach (Transform slot in root)
                {
                    PranamBase pranam = slot.GetComponent<PranamBase>();
                    MeshRenderer renderer = slot.GetComponent<MeshRenderer>();
                    if (renderer != null && (slot.name == "NONE" || pranam == null ||
                        !pranam.RequiresArcInitialization || !pranam.IsArcInitialized || !pranam.IsRuntimeReady))
                    {
                        Check(!renderer.enabled, "NONE・未初期化・扇形を使わないスロットの範囲を描画しない: " + slot.name);
                    }
                }
            }
        }

        /// <summary>
        /// オブスクラを使う敵が攻撃者の視界から外れるとマップから消え、再視認で戻ることを確認します。
        /// </summary>
        private static async Awaitable ValidateObscuraMapAsync(UnitBehavior attacker, UnitBehavior enemy)
        {
            Vector3 direction = enemy.MicroUnitBehavior.transform.position - attacker.MicroUnitBehavior.transform.position;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            var mapRenderers = new List<Renderer>(enemy.TacticalMapUnitBehavior.Model.GetComponentsInChildren<Renderer>(true));
            mapRenderers.AddRange(enemy.MacroUnitBehavior.Model.GetComponentsInChildren<Renderer>(true));
            mapRenderers.AddRange(enemy.MicroUnitBehavior.Model.GetComponentsInChildren<Renderer>(true));
            Renderer[] renderers = mapRenderers.ToArray();
            Check(renderers.Length > 0, "敵のマップモデルが存在する");
            attacker.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(yaw + 180.0f);
            await WaitAsync(() => Array.TrueForAll(renderers, renderer => renderer.gameObject.layer == LayerMask.NameToLayer("Stealth")),
                3.0f, "攻撃者が視線を外すと全モデルがStealthレイヤーになる");
            Check(!enemy.TacticalMapUnitBehavior.UnitCamera.enabled,
                "敵のカメラが共有ミニマップへ上書き描画しない");
            Check(enemy.IsStealthActive && UnitManager.Instance.ControlledUnitId == attacker.PlayerId,
                "マップ演出で隠密と攻撃者の操作権限を維持");
            attacker.MicroUnitBehavior.AlignPerspectiveAndPranamYaw(yaw);
            await WaitAsync(() => Array.TrueForAll(renderers, renderer => renderer.gameObject.layer == LayerMask.NameToLayer("Unit")),
                3.0f, "攻撃者が敵を再視認すると全モデルがUnitレイヤーに戻る");
        }

        /// <summary>
        /// 同じ経路の進入で、爆発・隠密解除・拘束の実効果が生じることを確認します。
        /// </summary>
        private static async Awaitable ValidateTrapAsync(PranamData weapon, UnitBehavior enemy)
        {
            float health = enemy.Status.CurrentHealth;
            if (weapon is StealthBreakTrapperPranamData)
            {
                Check(enemy.IsStealthActive, "アキエスへの進入前は隠密");
                await WaitAsync(() => !enemy.IsStealthActive, 12.0f, "アキエスの隠密解除");
            }
            else if (weapon is GravityRestraintTrapperPranamData)
            {
                await WaitAsync(() => enemy.MicroUnitBehavior.IsMovementLocked && enemy.Status.MigrationPath.Count > 0,
                    12.0f, "レーテで移動経路を残して拘束");
            }
            else if (weapon is ExplosiveTrapperPranamData)
            {
                await WaitAsync(() => enemy == null || enemy.Status.CurrentHealth < health, 12.0f, "ファレの爆発ダメージ");
            }
        }

        /// <summary>
        /// 副作用のない条件を実時間の期限付きで待機します。
        /// </summary>
        private static async Awaitable WaitAsync(Func<bool> condition, float timeout, string message)
        {
            float deadline = Time.realtimeSinceStartup + timeout;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline)
                {
                    throw new TimeoutException(message);
                }

                await Awaitable.NextFrameAsync();
            }
        }

        /// <summary>
        /// 最終表示をPNGへ保存し、描画先を必ず復元します。
        /// </summary>
        private static void SaveFrame(string name)
        {
            Camera camera = GameObject.Find("Pranam Capture Camera").GetComponent<Camera>();
            var target = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory("output/PranamCapture");
                File.WriteAllBytes("output/PranamCapture/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(pixels);
            }
        }

        /// <summary>
        /// Inspector以外の検証専用設定へアクセスします。
        /// </summary>
        private static T Read<T>(object target, string name)
        {
            return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        /// <summary>
        /// 検証する兵装や表示状態を指定します。
        /// </summary>
        private static void Write(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        /// <summary>
        /// UI操作と同じ試行開始・リセット処理を実行します。
        /// </summary>
        private static object Invoke(object target, string name)
        {
            return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        }

        /// <summary>
        /// 検証条件に一致しない場合は中止します。
        /// </summary>
        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        /// <summary>
        /// 実際の兵装処理へ通常の攻撃入力を供給します。
        /// </summary>
        private sealed class HoldInput : IUnitInput
        {
            public UnitInputState CurrentState => new UnitInputState
            {
                IsPrimaryHeld = true,
                IsPrimaryPressed = true,
                SelectedSlotNumber = UnitInputState.NoSlotSelected
            };
        }
    }
}
