using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実際のPhysX地形に対する歩行・段差・傾斜・跳躍・通過拒否を検証します。
    /// </summary>
    public static class MicroTraversalValidation
    {
        private static readonly Vector3 s_origin = new(20000.0f, 0.0f, 20000.0f);
        private static Scene s_scene;

        /// <summary>
        /// 編集中の地形を変更せず、一時シーンで移動処理を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Micro Terrain Traversal")]
        public static void Run()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewPreviewScene();
            s_scene = scene;
            try
            {
                ContinuousWalkingIntervals();
                SampledTerrainExecution();
                GroundContactHeightChanges();
                FlatAndTriggerGround(false);
                FlatAndTriggerGround(true);
                Slope();
                Stairs();
                JumpAndRoof();
                Gap();
                DropFromRoof();
                InterruptedJumpAndRestore();
                CurvedContinuation();
                LowCeilingAndTallWall();
                StopAndResume();
                DynamicObstacle();
                FrameIntervals();
                BoardBuildingSteps();
                LocalWallDetours();
                JumpingWallDetour();
                DynamicJumpOverBuilding();
                ShorterAirborneDuration();
                HeightBasedAirborneDuration();
                TerrainOnlyHeights();
                UnevenSingleMesh();
                WalkableStepBoundary();
                SlowWalkingPreservesSubpixelDistance();
                StalledMovementRecovery();
                Debug.Log("PASS: 13 baseline Micro traversal scenarios and actual Buildings ascent/descent with Space exclusion.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                if (previous.IsValid())
                {
                    SceneManager.SetActiveScene(previous);
                }
            }
        }

        /// <summary>
        /// 大きなワールド座標でも、1更新分が座標精度未満の低速歩行を継続できます。
        /// </summary>
        private static void SlowWalkingPreservesSubpixelDistance()
        {
            var root = CreateFixture("Slow Walking Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 20));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(1, 1, 0),
                    Vector3.zero, 0.01f, 1), "Slow walk plan failed.");
                float initial = motor.Position.x;
                for (int index = 0; index < 120; index++)
                {
                    motor.Advance(1.0f / 60.0f, 0.01f, false);
                }

                Check(motor.Position.x > initial + 0.01f, "Subpixel movement distance was discarded.");
                Check(Mathf.Abs(motor.Position.x - initial - 0.02f) < 0.002f, "Coordinate rounding changed walking speed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 高い壁で復旧を拒否し、壁がなくなれば同じ行き先へ移動できることを確認します。
        /// </summary>
        private static void StalledMovementRecovery()
        {
            var root = CreateFixture("Recovery Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 20));
                Collider wall = Box(root.transform, new Vector3(4, 100, 0), new Vector3(2, 200, 20)).GetComponent<Collider>();
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Vector3 start = s_origin + Vector3.up;
                Vector3 target = s_origin + new Vector3(8, 1, 0);
                Check(!motor.TryPrepare(start, target, Vector3.zero, 8, 1), "Tall wall should reject the normal plan.");
                Check(!motor.TryPrepareWithRecovery(start, target, Vector3.zero, 8, 1) && !motor.IsPrepared,
                    "Recovery accepted a route through the wall.");
                wall.enabled = false;
                Physics.SyncTransforms();
                Check(motor.TryPrepareWithRecovery(start, target, Vector3.zero, 8, 1),
                    "Recovery rejected the newly clear route.");
                motor.Advance(0.1f, 8, false);
                wall.enabled = true;
                Physics.SyncTransforms();
                motor.Advance(0.8f, 8, false);
                Check(!motor.IsComplete && motor.Position.x < s_origin.x + 3.0f,
                    "Recovery crossed a wall that appeared after planning.");
                wall.enabled = false;
                Physics.SyncTransforms();
                Complete(motor);
                Check(Vector3.Distance(motor.Position, motor.Target) < 0.001f, "Recovery did not reach the destination.");
                motor.Reset();
                Check(!motor.IsPrepared, "Reset retained the recovery plan.");
                Check(motor.TryPrepare(motor.Position, s_origin + new Vector3(10, 1, 0),
                    Vector3.zero, 8, 1), "Normal movement did not resume after recovery.");
                Complete(motor);
                Check(!motor.TryPrepareWithRecovery(motor.Position, s_origin + new Vector3(100, 1, 0), Vector3.zero, 8, 1),
                    "Recovery accepted a destination without ground.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 通常の床とTrigger床の両方で、加速しながら最後まで接地移動します。
        /// </summary>
        private static void FlatAndTriggerGround(bool trigger)
        {
            var root = CreateFixture("Traversal Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 20), trigger);
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1), "Flat plan failed.");
                motor.Advance(0.1f, 8, false);
                Check(motor.Position.x > s_origin.x && motor.Position.x < s_origin.x + 1, "Walking has no acceleration.");
                Complete(motor);
                Check(Mathf.Abs(motor.Position.y - 1.06f) < 0.03f, "Ground contact height is inconsistent.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 斜面に沿って歩き、床の固定高さを使用しないことを確認します。
        /// </summary>
        private static void Slope()
        {
            var root = CreateFixture("Slope Fixture");
            try
            {
                GameObject ramp = Box(root.transform, new Vector3(0, 2, 0), new Vector3(14, 0.5f, 6));
                ramp.transform.rotation = Quaternion.Euler(0, 0, 20);
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryProject(s_origin + new Vector3(-4, 2, 0), out Vector3 start), "Slope start projection failed.");
                Check(motor.TryProject(s_origin + new Vector3(4, 4, 0), out Vector3 end), "Slope end projection failed.");
                Check(motor.TryPrepare(start, end, Vector3.zero, 8, 1), "Slope plan failed.");
                Complete(motor);
                Check(motor.Position.y > start.y + 2, "Slope does not change actual standing height.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 小さな階段をジャンプせず歩行で越えられることを確認します。
        /// </summary>
        private static void Stairs()
        {
            var root = CreateFixture("Stairs Fixture");
            try
            {
                Box(root.transform, new Vector3(3, -1, 0), new Vector3(30, 2, 10));
                for (int index = 1; index <= 4; index++)
                {
                    float height = index * 0.3f;
                    Box(root.transform, new Vector3(index + 1, height * 0.5f, 0), new Vector3(1, height, 5));
                }

                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(5, 2.2f, 0), Vector3.zero, 8, 1), "Stair plan failed.");
                for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                    Check(!motor.IsAirborne, "Small stairs unexpectedly require a jump.");
                }

                Check(motor.IsComplete, "Stair movement did not complete.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 通常時と加速時のジャンプで建物の屋根へ着地し、加速時は滞空時間が短くなることを確認します。
        /// </summary>
        private static void JumpAndRoof()
        {
            var root = CreateFixture("Roof Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(6, 1, 0), new Vector3(6, 2, 6));
                Physics.SyncTransforms();
                int normalAirborneFrames = CountRoofJumpAirborneFrames(8.0f, 1.0f);
                int boostedAirborneFrames = CountRoofJumpAirborneFrames(16.0f, 2.0f);
                Check(boostedAirborneFrames > 0 && Mathf.Abs(normalAirborneFrames - 2 * boostedAirborneFrames) <= 2,
                    "Accelerated roof jump did not halve the time airborne.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 同じ屋根への着地を確認し、空中にいた更新回数を返します。
        /// </summary>
        private static int CountRoofJumpAirborneFrames(float speed, float jumpSpeedMultiplier)
        {
            MicroTraversalMotor motor = CreateMotor();
            Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(6, 3, 0), Vector3.zero, 8, 1), "Roof jump plan failed.");
            int airborneFrames = 0;
            for (int index = 0; index < 1200 && !motor.IsComplete; index++)
            {
                motor.Advance(1.0f / 120, speed, false, jumpSpeedMultiplier);
                if (motor.IsAirborne)
                {
                    if (airborneFrames == 0)
                    {
                        Check(motor.Position.x < s_origin.x + 1.5f && motor.Velocity.x > 0.0f,
                            "Roof jump should take off ahead of the wall and move forward immediately.");
                    }

                    airborneFrames++;
                }
            }

            Check(motor.IsComplete && airborneFrames > 0 && Mathf.Abs(motor.Position.y - 3.06f) < 0.03f,
                "Roof jump did not land on geometry.");
            return airborneFrames;
        }

        /// <summary>
        /// 小さな隙間を越える自動ジャンプを確認します。
        /// </summary>
        private static void Gap()
        {
            var root = CreateFixture("Gap Fixture");
            try
            {
                Box(root.transform, new Vector3(-2, -1, 0), new Vector3(6, 2, 10));
                Box(root.transform, new Vector3(7, -1, 0), new Vector3(6, 2, 10));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(7, 1, 0), Vector3.zero, 8, 1), "Gap plan failed.");
                Complete(motor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 屋根から地面への下降も同じ地形判定と重力で完了します。
        /// </summary>
        private static void DropFromRoof()
        {
            var root = CreateFixture("Drop Fixture");
            try
            {
                Box(root.transform, new Vector3(3, -1, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(-2, 1, 0), new Vector3(6, 2, 6));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + new Vector3(-2, 3.06f, 0),
                    s_origin + new Vector3(6, 1, 0), Vector3.zero, 8, 1), "Roof drop plan failed.");
                Complete(motor);
                Check(Mathf.Abs(motor.Position.y - 1.06f) < 0.03f, "Drop did not land on lower terrain.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 空中の移動ロックで水平移動を止め、重力で接地してから再開します。
        /// </summary>
        private static void InterruptedJumpAndRestore()
        {
            var root = CreateFixture("Interrupted Jump Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(6, 1, 0), new Vector3(6, 2, 6));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(6, 3, 0), Vector3.zero, 8, 1), "Interrupted jump plan failed.");
                for (int index = 0; index < 600 && !motor.IsAirborne; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                }

                Check(motor.IsAirborne, "Jump never started.");
                MicroTraversalMotor restored = CreateMotor();
                Check(restored.Restore(motor.Position, motor.Target, motor.Velocity, true, 8, 1, motor.LandingPosition,
                    motor.CurrentGravity), "Airborne host restore failed.");
                for (int index = 0; index < 1200 && !restored.IsComplete; index++)
                {
                    Vector3 previous = restored.Position;
                    restored.Advance(1.0f / 120, 8, false);
                    Check(Vector3.Distance(previous, restored.Position) < 0.5f, "Restored flight snaps from landing to cell center.");
                }

                Check(restored.IsComplete, "Restored flight did not complete.");
                float x = motor.Position.x;
                motor.Advance(0.5f, 8, true);
                Check(Mathf.Abs(motor.Position.x - x) < 0.01f && !motor.IsAirborne, "Movement lock did not fall vertically.");
                Complete(motor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 次のマスへ速度を引き継ぎ、曲がり角を狭い経路内で連続して通過します。
        /// </summary>
        private static void CurvedContinuation()
        {
            var root = CreateFixture("Curve Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 4), new Vector3(30, 2, 30));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(7, 1, 0), Vector3.zero, 8, 1), "First corner leg failed.");
                Complete(motor);
                Vector3 velocity = motor.Velocity;
                Vector3 start = motor.Position;
                Check(velocity.magnitude > 1.0f, "Velocity was discarded at a waypoint.");
                Check(motor.TryPrepare(start, s_origin + new Vector3(8, 1, 8), velocity, 8, 1), "Second corner leg failed.");
                motor.Advance(1.0f / 60, 8, false);
                Check(motor.Velocity.magnitude > 1.0f && motor.Position.x > start.x, "Corner failed to preserve incoming direction.");
                Complete(motor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 身体が入らない天井と能力を越える壁は出発前に拒否します。
        /// </summary>
        private static void LowCeilingAndTallWall()
        {
            var root = CreateFixture("Blocked Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(5, 5, 0), new Vector3(1, 10, 8));
                Physics.SyncTransforms();
                Check(!CreateMotor().TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1), "Tall wall accepted.");
                GameObject ceiling = Box(root.transform, new Vector3(-4, 1.5f, 0), new Vector3(3, 0.5f, 5));
                Physics.SyncTransforms();
                Check(!CreateMotor().TryPrepare(s_origin + new Vector3(-4, 1, 0),
                    s_origin + new Vector3(-8, 1, 0), Vector3.zero, 8, 1), "Low ceiling accepted.");
                UnityEngine.Object.DestroyImmediate(ceiling);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 速度ゼロで停止し、ロック解除後に現在地から移動を再開します。
        /// </summary>
        private static void StopAndResume()
        {
            var root = CreateFixture("Stop Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1), "Stop plan failed.");
                motor.Advance(0.2f, 8, false);
                motor.Advance(0.2f, 0, false);
                Vector3 stopped = motor.Position;
                motor.Advance(0.2f, 0, false);
                Check(Vector3.Distance(motor.Position, stopped) < 0.005f, "Stopped movement continued.");
                motor.Advance(0.1f, 8, true);
                Complete(motor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 出発後に現れた障害物では現在位置に停止し、除去後に同じ経路を再開します。
        /// </summary>
        private static void DynamicObstacle()
        {
            var root = CreateFixture("Dynamic Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1), "Dynamic fixture plan failed.");
                motor.Advance(0.2f, 8, false);
                Vector3 previous = motor.Position;
                GameObject wall = Box(root.transform, new Vector3(previous.x - s_origin.x + 1.0f, 5, 0), new Vector3(0.5f, 10, 6));
                Physics.SyncTransforms();
                motor.Advance(0.5f, 8, false);
                Check(motor.Position.x >= previous.x && motor.Position.x < wall.transform.position.x,
                    "Dynamic obstacle causes rollback or tunneling.");
                UnityEngine.Object.DestroyImmediate(wall);
                Physics.SyncTransforms();
                Complete(motor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 更新頻度が違っても、同じ地形上の同じ場所へ到着することを確認します。
        /// </summary>
        private static void FrameIntervals()
        {
            var root = CreateFixture("Intervals Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Physics.SyncTransforms();
                foreach (float delta in new[] { 1.0f / 30, 1.0f / 60, 1.0f / 144 })
                {
                    MicroTraversalMotor motor = CreateMotor();
                    Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1), "Interval plan failed.");
                    for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                    {
                        motor.Advance(delta, 8, false);
                    }

                    Check(motor.IsComplete && Mathf.Abs(motor.Position.x - (s_origin.x + 8)) < 0.01f, "Frame interval changes arrival.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// テスト専用にDefaultレイヤーの地形を使うモーターを生成します。
        /// </summary>
        private static MicroTraversalMotor CreateMotor()
        {
            return CreateMotor(3.0f);
        }

        /// <summary>
        /// 検証する迂回幅を指定して移動モーターを生成します。
        /// </summary>
        private static MicroTraversalMotor CreateMotor(float deviation, float? gravity = null, bool heightTiming = true,
            float maximumJumpHeight = 6.0f, float footOffset = 1.0f, AnimationCurve jumpDurationByHeight = null)
        {
            var settings = new MicroTraversalSettings();
            if (gravity.HasValue)
            {
                typeof(MicroTraversalSettings).GetField("_gravity", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(settings, gravity.Value);
            }
            typeof(MicroTraversalSettings).GetField("_maximumJumpHeight", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(settings, maximumJumpHeight);
            typeof(MicroTraversalSettings).GetField("_useHeightBasedJumpTiming", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(settings, heightTiming);
            if (jumpDurationByHeight != null)
            {
                typeof(MicroTraversalSettings).GetField("_jumpDurationByHeight", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(settings, jumpDurationByHeight);
            }

            typeof(MicroTraversalSettings).GetField("_terrainLayers", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(settings, (LayerMask)1);
            typeof(MicroTraversalSettings).GetField("_maximumRouteDeviation", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(settings, deviation);
            var owner = new GameObject("Motor Owner");
            SceneManager.MoveGameObjectToScene(owner, s_scene);
            return new MicroTraversalMotor(settings, owner.transform, footOffset);
        }

        /// <summary>
        /// 重なる壁を左右へ迂回し、設定幅を越える経路や通行不能な壁を拒否することを確認します。
        /// </summary>
        private static void LocalWallDetours()
        {
            var root = CreateFixture("Detour Fixture");
            try
            {
                Box(root.transform, new Vector3(5, -1, 0), new Vector3(30, 2, 20));
                GameObject wall = Box(root.transform, new Vector3(4, 5, 0), new Vector3(1, 10, 2));
                Physics.SyncTransforms();
                Vector3 start = s_origin + Vector3.up;
                Vector3 end = s_origin + new Vector3(10, 1, 0);
                Check(!CreateMotor(0).TryPrepare(start, end, Vector3.zero, 8, 1), "Disabled detour unexpectedly passed the wall.");
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(start, end, Vector3.zero, 8, 1), "Local wall detour plan failed.");
                float deviation = 0;
                for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                    deviation = Mathf.Max(deviation, Mathf.Abs(motor.Position.z - s_origin.z));
                    Check(!motor.IsAirborne && Mathf.Abs(motor.Position.z - s_origin.z) <= 3.01f, "Detour leaves its corridor or jumps instead of walking.");
                }

                Check(motor.IsComplete && deviation > 1 && Vector3.Distance(motor.Position, end) < 0.1f,
                    "Detour does not bypass the wall and return to the destination.");
                wall.transform.localScale = new Vector3(1, 10, 9);
                Physics.SyncTransforms();
                Check(!CreateMotor().TryPrepare(start, end, Vector3.zero, 8, 1), "Detour exceeded its configured width.");
                UnityEngine.Object.DestroyImmediate(wall);
                Physics.SyncTransforms();
                motor = CreateMotor();
                Check(motor.TryPrepare(start, end, Vector3.zero, 8, 1), "Dynamic detour initial plan failed.");
                motor.Advance(0.1f, 8, false);
                Box(root.transform, new Vector3(4, 5, 0), new Vector3(1, 10, 2));
                Physics.SyncTransforms();
                Complete(motor);
                Debug.Log("PASS: static/dynamic Wall detours, bounded deviation, disabled detours and exact destination.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 建物へ上がる踏み切り位置に壁が重なっていても、横へずらした跳躍で到着します。
        /// </summary>
        private static void JumpingWallDetour()
        {
            var root = CreateFixture("Jump Detour Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 16));
                Box(root.transform, new Vector3(6, 1, 0), new Vector3(6, 2, 8));
                Box(root.transform, new Vector3(3, 5, 0), new Vector3(1, 10, 1.6f));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(6, 3, 0), Vector3.zero, 8, 1),
                    "Roof detour jump plan failed.");
                bool jumped = false;
                float deviation = 0;
                for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                    jumped |= motor.IsAirborne;
                    deviation = Mathf.Max(deviation, Mathf.Abs(motor.Position.z - s_origin.z));
                }

                Check(motor.IsComplete && jumped && deviation > 0.8f && deviation <= 3.01f,
                    "Roof jump did not detour within the route corridor.");
                Debug.Log("PASS: sideways detour with automatic roof jump.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 移動開始後に建物へ接触した場合も、現在位置からジャンプを計画して越えます。
        /// </summary>
        private static void DynamicJumpOverBuilding()
        {
            var root = CreateFixture("Dynamic Building Jump Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 20));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1),
                    "Dynamic building initial plan failed.");
                motor.Advance(0.1f, 8, false);
                Box(root.transform, new Vector3(4, 1, 0), new Vector3(2, 2, 10));
                Physics.SyncTransforms();
                bool jumped = false;
                for (int index = 0; index < 1800 && !motor.IsComplete; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                    jumped |= motor.IsAirborne;
                }

                Check(motor.IsComplete && jumped && Mathf.Abs(motor.Position.x - s_origin.x - 8) < 0.01f,
                    "Contact with a building did not replan into a jump over it.");
                Debug.Log("PASS: contact with a new building replans into a jump and reaches the original destination.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 上昇・下降とも従来より滞空時間が短く、同じ足場へ到着することを確認します。
        /// </summary>
        private static void ShorterAirborneDuration()
        {
            var root = CreateFixture("Airborne Duration Fixture");
            try
            {
                Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(6, 1, 0), new Vector3(6, 2, 6));
                Physics.SyncTransforms();
                Vector3 ground = s_origin + Vector3.up;
                Vector3 roof = s_origin + new Vector3(6, 3.06f, 0);
                foreach (bool descending in new[] { false, true })
                {
                    Vector3 start = descending ? roof : ground;
                    Vector3 end = descending ? ground : roof;
                    float previous = MeasureAirborneDuration(CreateMotor(3, 30, false), start, end);
                    float current = MeasureAirborneDuration(CreateMotor(3, null, false), start, end);
                    Check(current < previous * 0.9f, $"Airborne duration was not shortened: descending={descending}, {previous} -> {current}");
                    Debug.Log($"PASS: airborne duration descending={descending}: {previous:F3}s -> {current:F3}s.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 同じ速度で目的地まで進め、空中状態の合計時間を測定します。
        /// </summary>
        private static float MeasureAirborneDuration(MicroTraversalMotor motor, Vector3 start, Vector3 end, float speed = 8.0f,
            float clearance = 1.0f)
        {
            Check(motor.TryPrepare(start, end, Vector3.zero, speed, clearance), $"Airborne timing plan failed: {start} -> {end}.");
            float duration = 0;
            for (int index = 0; index < 1800 && !motor.IsComplete; index++)
            {
                motor.Advance(1.0f / 120, speed, false);
                if (motor.IsAirborne)
                {
                    duration += 1.0f / 120;
                }
            }

            Check(motor.IsComplete && Vector3.Distance(motor.Position, end) < 0.1f, "Airborne timing changed the destination.");
            return duration;
        }

        /// <summary>
        /// 実際の1段相当の高さ20を含め、低い段差ほど短く浮遊し、到着位置を維持することを確認します。
        /// </summary>
        private static void HeightBasedAirborneDuration()
        {
            float previousDuration = 0;
            foreach (float height in new[] { 2.0f, 20.0f, 40.0f, 90.0f })
            {
                var root = CreateFixture("Height Timing Fixture");
                try
                {
                    Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                    Box(root.transform, new Vector3(6, height * 0.5f, 0), new Vector3(6, height, 6));
                    Physics.SyncTransforms();
                    Vector3 start = s_origin + new Vector3(-3, 1, 0);
                    Vector3 end = s_origin + new Vector3(6, height + 1.06f, 0);
                    float before = MeasureAirborneDuration(CreateMotor(3, null, false, 150), start, end, 25, 2);
                    MicroTraversalMotor timedMotor = CreateMotor(3, null, true, 150,
                        jumpDurationByHeight: AnimationCurve.Linear(0, 0.16f, 130, 1));
                    float after = MeasureAirborneDuration(timedMotor, start, end, 25, 2);
                    Check(after < before * 0.7f && after > previousDuration, $"Height timing is inconsistent at {height}: {before} -> {after}");
                    if (height <= 20)
                    {
                        Check(after <= 0.35f, "A low step still has prolonged airborne movement.");
                    }

                    previousDuration = after;
                    Debug.Log($"PASS: height {height}, airborne {before:F3}s -> {after:F3}s at speed 25.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        /// <summary>
        /// マス相当の入力高さを変えても、実地形の標高と端数を含む凹凸に沿って移動します。
        /// </summary>
        private static void TerrainOnlyHeights()
        {
            var root = CreateFixture("Terrain Only Height Fixture");
            try
            {
                Box(root.transform, new Vector3(4, 499, 0), new Vector3(30, 2, 10));
                Box(root.transform, new Vector3(6, 501.65f, 0), new Vector3(6, 3.3f, 6));
                Box(root.transform, new Vector3(6.5f, 503.45f, 0), new Vector3(1, 0.3f, 4));
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                foreach (float heightHint in new[] { -9000.0f, 0.0f, 9000.0f })
                {
                    Check(motor.TryProject(s_origin + new Vector3(6.5f, heightHint, 0), out Vector3 projected) &&
                        Mathf.Abs(projected.y - 504.66f) < 0.03f, "Ground projection still depends on a cell-height hint.");
                }

                Vector3 start = s_origin + new Vector3(0, 501.06f, 0);
                Vector3 end = s_origin + new Vector3(8, -9000, 0);
                Check(motor.TryPrepare(start, end, Vector3.zero, 8, 1), "Arbitrary cell-height hint blocked terrain movement.");
                Complete(motor);
                Check(Mathf.Abs(motor.Position.y - 504.36f) < 0.03f, "Movement did not finish on the actual uneven roof.");
                Check(motor.TryPrepare(motor.Position, s_origin + new Vector3(0, 9000, 0), Vector3.zero, 8, 1),
                    "Descent still depends on the cell height.");
                Complete(motor);
                Check(Mathf.Abs(motor.Position.y - 501.06f) < 0.03f, "Descent did not return to the actual terrain elevation.");
                Debug.Log("PASS: terrain elevation 500, fractional roof/steps, arbitrary +/-9000 cell-height hints and ascent/descent.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 一体の凹凸メッシュで、遠くの最高点に影響されず足元の小段差を歩きます。
        /// </summary>
        private static void UnevenSingleMesh()
        {
            var root = CreateFixture("Uneven Single Mesh Fixture");
            var mesh = new Mesh();
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(cube, s_scene);
            Mesh cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(cube);
            try
            {
                mesh.CombineMeshes(new[]
                {
                    new CombineInstance { mesh = cubeMesh, transform = Matrix4x4.TRS(new Vector3(4, -1, 0), Quaternion.identity, new Vector3(30, 2, 20)) },
                    new CombineInstance { mesh = cubeMesh, transform = Matrix4x4.TRS(new Vector3(5, 0.15f, 0), Quaternion.identity, new Vector3(6, 0.3f, 4)) },
                    new CombineInstance { mesh = cubeMesh, transform = Matrix4x4.TRS(new Vector3(4, 5, 7), Quaternion.identity, new Vector3(6, 10, 2)) }
                });
                var terrain = new GameObject("Uneven Roof", typeof(MeshCollider));
                terrain.transform.SetParent(root.transform);
                terrain.transform.position = s_origin;
                terrain.GetComponent<MeshCollider>().sharedMesh = mesh;
                Physics.SyncTransforms();
                MicroTraversalMotor motor = CreateMotor();
                Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(6, 9999, 0), Vector3.zero, 8, 1),
                    "Single uneven mesh walking plan failed.");
                for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                {
                    motor.Advance(1.0f / 120, 8, false);
                    Check(!motor.IsAirborne, "A small local step was treated as the distant top of the building.");
                }

                Check(motor.IsComplete && Mathf.Abs(motor.Position.y - 1.36f) < 0.03f, "Uneven mesh walk did not arrive on the local surface.");
                Debug.Log("PASS: single uneven mesh, local 0.3 step walking and unrelated height-10 peak.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>
        /// 小さな実段差は歩行し、歩行能力を越える段差だけ自動ジャンプすることを確認します。
        /// </summary>
        private static void WalkableStepBoundary()
        {
            foreach (float footOffset in new[] { 1.0f, 2.0f, 3.0f })
            {
                float stepHeight = new MicroTraversalSettings().GetStepHeight(footOffset * 2.0f);
                foreach (float height in new[] { stepHeight * 0.75f, stepHeight, stepHeight * 1.5f })
                {
                    var root = CreateFixture("Walkable Step Boundary Fixture");
                    try
                    {
                        Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                        Box(root.transform, new Vector3(6, height * 0.5f, 0), new Vector3(6, height, 6));
                        Physics.SyncTransforms();
                        MicroTraversalMotor motor = CreateMotor(3, footOffset: footOffset);
                        Check(motor.TryPrepare(s_origin + Vector3.up * footOffset, s_origin + new Vector3(6, -9999, 0), Vector3.zero, 8, 1),
                            $"Step boundary plan failed at height {height}.");
                        bool jumped = false;
                        for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                        {
                            motor.Advance(1.0f / 120, 8, false);
                            jumped |= motor.IsAirborne;
                        }

                        Check(motor.IsComplete && jumped == (height > stepHeight),
                            $"Small step walking/jump classification is incorrect at height {height}.");
                        Check(motor.TryPrepare(motor.Position, s_origin + new Vector3(0, 9999, 0), Vector3.zero, 8, 1),
                            $"Step boundary descent failed at height {height}.");
                        jumped = false;
                        for (int index = 0; index < 1200 && !motor.IsComplete; index++)
                        {
                            motor.Advance(1.0f / 120, 8, false);
                            jumped |= motor.IsAirborne;
                        }

                        Check(motor.IsComplete && jumped == (height > stepHeight),
                            $"Small step descent walking/jump classification is incorrect at height {height}.");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                }
            }

            Debug.Log("PASS: body heights 2/4/6, proportional walking limits 0.4/0.8/1.2 and larger steps jump, up/down.");
        }

        /// <summary>
        /// 平面と端数の小段差を斜めに横断し、到着予定時刻で更新を分割しても停止しないことを確認します。
        /// </summary>
        private static void ContinuousWalkingIntervals()
        {
            foreach (float height in new[] { 0.0f, 0.13f, 0.37f, 0.4f })
            {
                var root = CreateFixture("Continuous Walking Fixture");
                try
                {
                    Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                    if (height > 0.0f)
                    {
                        Box(root.transform, new Vector3(6.137f, height * 0.5f, 0), new Vector3(6, height, 6));
                    }

                    Physics.SyncTransforms();
                    foreach (float speed in new[] { 1.0f, 8.0f, 25.0f })
                    {
                        foreach (int frameRate in new[] { 30, 60, 144 })
                        {
                            MicroTraversalMotor motor = CreateMotor();
                            Vector3 start = s_origin + new Vector3(0.071f, 1, -0.173f);
                            Vector3 target = s_origin + new Vector3(6.239f, 1, 0.791f);
                            for (int direction = 0; direction < 2; direction++)
                            {
                                Check(motor.TryPrepare(direction == 0 ? start : motor.Position,
                                    direction == 0 ? target : start, Vector3.zero, speed, 1), "Continuous walking plan failed.");
                                for (int frame = 0; frame < frameRate * 15 && !motor.IsComplete; frame++)
                                {
                                    float interval = Mathf.Min(1.0f / frameRate, motor.GetSecondsToArrival(speed));
                                    motor.Advance(interval, speed, false);
                                }

                                Check(motor.IsComplete,
                                    $"Continuous walk stalled: height={height}, speed={speed}, fps={frameRate}, direction={direction}, position={motor.Position}, target={motor.Target}.");
                            }
                        }
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            Debug.Log("PASS: flat/fractional steps, diagonal ascent/descent, speeds 1/8/25, 30/60/144 Hz and arrival-time subdivision.");
        }

        /// <summary>
        /// 段差の端と経路サンプルが一致しない地形でも、成立した移動計画を最後まで実行します。
        /// </summary>
        private static void SampledTerrainExecution()
        {
            var random = new System.Random(21731);
            int accepted = 0;
            for (int trial = 0; trial < 160; trial++)
            {
                var root = CreateFixture("Sampled Terrain Fixture");
                try
                {
                    Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                    float height = 0.05f + (float)random.NextDouble() * 1.15f;
                    float width = 0.15f + (float)random.NextDouble() * 3.0f;
                    float edge = 2.5f + (float)random.NextDouble();
                    Box(root.transform, new Vector3(edge + width * 0.5f, height * 0.5f, 0), new Vector3(width, height, 6));
                    Physics.SyncTransforms();
                    float speed = 1.0f + (float)random.NextDouble() * 29.0f;
                    MicroTraversalMotor motor = CreateMotor();
                    if (!motor.TryPrepare(s_origin + new Vector3(0.071f, 1, -0.173f),
                        s_origin + new Vector3(8.239f, 1, 0.791f), Vector3.zero, speed, 1))
                    {
                        continue;
                    }

                    accepted++;
                    for (int frame = 0; frame < 1800 && !motor.IsComplete; frame++)
                    {
                        motor.Advance(Mathf.Min(1.0f / 120, motor.GetSecondsToArrival(speed)), speed, false);
                    }

                    Check(motor.IsComplete,
                        $"Sampled terrain stalled: trial={trial}, height={height}, width={width}, edge={edge}, speed={speed}, position={motor.Position}, target={motor.Target}.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            Check(accepted >= 100, "Too few terrain plans were exercised.");
            Debug.Log($"PASS: {accepted} deterministic fractional terrain plans completed.");
        }

        /// <summary>
        /// 平面の接地高が計画時から少し変わっても、古い高さへ近づき続けて停止しないことを確認します。
        /// </summary>
        private static void GroundContactHeightChanges()
        {
            var root = CreateFixture("Ground Height Change Fixture");
            try
            {
                GameObject ground = Box(root.transform, new Vector3(4, -1, 0), new Vector3(30, 2, 10));
                foreach (float height in new[] { 0.025f, -0.025f })
                {
                    ground.transform.position = s_origin + new Vector3(4, -1, 0);
                    Physics.SyncTransforms();
                    MicroTraversalMotor motor = CreateMotor();
                    Check(motor.TryPrepare(s_origin + Vector3.up, s_origin + new Vector3(8, 1, 0), Vector3.zero, 8, 1),
                        "Changing ground plan failed.");
                    motor.Advance(0.1f, 8, false);
                    ground.transform.position += Vector3.up * height;
                    Physics.SyncTransforms();
                    Complete(motor);
                    Check(Mathf.Abs(motor.Position.y - (1.06f + height)) < 0.01f,
                        "Walking arrival used the obsolete planned ground height.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            Debug.Log("PASS: flat walking continues after +/-0.025 ground contact height changes.");
        }

        /// <summary>
        /// Buildingsの実メッシュで上り下りし、Spaceの仮想床に影響されないことを確認します。
        /// </summary>
        private static void BoardBuildingSteps()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Board/Buildings.prefab");
            Check(prefab != null, "Buildings prefab is missing.");
            var heights = new HashSet<int>();
            foreach (Component component in prefab.GetComponentsInChildren<Component>())
            {
                if (component == null || component.GetType().Name != "ProBuilderMesh")
                {
                    continue;
                }

                Mesh mesh = BuildTerrainMesh(component);
                int height = Mathf.RoundToInt(mesh.bounds.max.y);
                if (height < 1 || !heights.Add(height))
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                    continue;
                }

                var root = CreateFixture("Buildings Fixture");
                try
                {
                    var terrain = new GameObject(component.name, typeof(MeshCollider));
                    terrain.transform.SetParent(root.transform, false);
                    terrain.transform.position = s_origin;
                    terrain.layer = LayerMask.NameToLayer("Wall");
                    MeshCollider collider = terrain.GetComponent<MeshCollider>();
                    collider.sharedMesh = mesh;
                    collider.convex = true;
                    collider.isTrigger = true;
                    GameObject road = Box(root.transform, new Vector3(0, -0.65f, 0), new Vector3(200, 2, 200));
                    road.layer = LayerMask.NameToLayer("Wall");
                    foreach (string layer in new[] { "Space", "Road" })
                    {
                        GameObject virtualFloor = Box(root.transform, new Vector3(0, height + 10, 0), new Vector3(200, 1, 200), true);
                        virtualFloor.layer = LayerMask.NameToLayer(layer);
                    }
                    Physics.SyncTransforms();
                    var owner = CreateFixture("Buildings Motor Owner");
                    var settings = new MicroTraversalSettings();
                    Vector3 start = s_origin + new Vector3(mesh.bounds.min.x - 5, 3.41f, mesh.bounds.center.z);
                    foreach (float speed in new[] { 8.0f, 13.0f, 20.0f, 30.0f })
                    {
                        var motor = new MicroTraversalMotor(settings, owner.transform, 3.0f);
                        Vector3 end = s_origin + new Vector3(mesh.bounds.center.x, mesh.bounds.max.y + 3.06f, mesh.bounds.center.z);
                        Check(motor.TryProject(end, out end), $"Buildings roof projection failed: {height}");
                        Check(end.y < height + 4, "Space or Road virtual floor affects terrain projection.");
                        Check(motor.TryPrepare(start, end, Vector3.zero, speed, 2), $"Buildings ascent plan failed: {height}, speed {speed}");
                        Complete(motor, speed);
                        Check(motor.TryPrepare(motor.Position, start, Vector3.zero, speed, 2), $"Buildings descent plan failed: {height}, speed {speed}");
                        Complete(motor, speed);
                    }

                    Debug.Log($"PASS: Buildings height {height}, four speeds, ascent/descent and Space/Road exclusion.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }

            Check(heights.Count >= 4, "Too few Buildings height variants were tested.");
        }

        /// <summary>
        /// ProBuilderの保存済み頂点と面を使い、元Prefabを変更せず実寸の検証メッシュを作ります。
        /// </summary>
        private static Mesh BuildTerrainMesh(Component component)
        {
            var serialized = new SerializedObject(component);
            SerializedProperty positions = serialized.FindProperty("m_Positions");
            SerializedProperty faces = serialized.FindProperty("m_Faces");
            var vertices = new Vector3[positions.arraySize];
            Vector3 offset = component.transform.position;
            offset.y = 0;
            for (int index = 0; index < vertices.Length; index++)
            {
                vertices[index] = component.transform.TransformPoint(positions.GetArrayElementAtIndex(index).vector3Value) - offset;
            }

            var triangles = new List<int>();
            for (int index = 0; index < faces.arraySize; index++)
            {
                SerializedProperty indices = faces.GetArrayElementAtIndex(index).FindPropertyRelative("m_Indexes");
                for (int vertex = 0; vertex < indices.arraySize; vertex++)
                {
                    triangles.Add(indices.GetArrayElementAtIndex(vertex).intValue);
                }
            }

            var mesh = new Mesh();
            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 到着まで地形移動を進め、未到着なら位置付きのエラーを返します。
        /// </summary>
        private static void Complete(MicroTraversalMotor motor, float speed = 8.0f)
        {
            for (int index = 0; index < 1200 && !motor.IsComplete; index++)
            {
                motor.Advance(1.0f / 120, speed, false);
            }

            Check(motor.IsComplete, $"Traversal did not arrive: {motor.Position}, {motor.Target}, {motor.Progress}");
        }

        /// <summary>
        /// 編集シーンから独立した物理シーンへ検証用の地形を配置します。
        /// </summary>
        private static GameObject CreateFixture(string name)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, s_scene);
            return root;
        }

        /// <summary>
        /// 共通のテスト原点から指定した地形を配置します。
        /// </summary>
        private static GameObject Box(Transform parent, Vector3 position, Vector3 size, bool trigger = false)
        {
            var box = new GameObject("Terrain", typeof(BoxCollider));
            box.transform.SetParent(parent, false);
            box.transform.position = s_origin + position;
            box.transform.localScale = size;
            box.GetComponent<BoxCollider>().isTrigger = trigger;
            return box;
        }

        /// <summary>
        /// 不成立の条件を検証失敗として報告します。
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
