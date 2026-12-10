using System;
using System.IO;
using System.Reflection;
using System.Text;

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Unit;
using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 指定マスの足場と身体空間を、元の対戦シーンと検証用複製の両方で調査します。
    /// </summary>
    internal static class MicroMovementCellDiagnostics
    {
        /// <summary>
        /// 地面への全ヒットと、各ヒット上で身体を塞ぐColliderを記録します。
        /// </summary>
        public static void Analyze(SceneAsset sceneAsset, GameObject prefab, Vector2Int coordinate)
        {
            if (EditorApplication.isPlaying || sceneAsset == null || prefab == null)
            {
                throw new InvalidOperationException("再生を停止し、対戦シーンとUnit Prefabを指定してください。");
            }
            MicroUnitBehavior micro = prefab.GetComponentInChildren<MicroUnitBehavior>(true);
            if (micro == null || micro.Model == null)
            {
                throw new InvalidOperationException("MicroUnitのモデルが必要です。");
            }
            FieldInfo field = typeof(MicroUnitBehavior).GetField("_traversalSettings", BindingFlags.Instance | BindingFlags.NonPublic);
            MicroTraversalSettings settings = field?.GetValue(micro) as MicroTraversalSettings ?? new MicroTraversalSettings();
            string path = AssetDatabase.GetAssetPath(sceneAsset);
            var report = new StringBuilder();
            float footOffset = micro.Model.transform.lossyScale.y;
            report.AppendLine($"Scene={path}, Coordinate={coordinate}, FootOffset={footOffset:R}, " +
                $"Radius={settings.Radius:R}, BodyHeight={Mathf.Max(settings.BodyHeight, footOffset * 2):R}, " +
                $"MinNormalY={settings.MinimumGroundNormal:R}, Skin={settings.Skin:R}");
            using (var fixture = new MicroBattleMapFixture(path, settings.TerrainLayers))
            {
                if (!fixture.Cells.TryGetValue(coordinate, out var cell))
                {
                    throw new InvalidOperationException("指定座標にマスがありません。");
                }
                report.AppendLine($"World={cell.Position:F6}, Floor={cell.Floor}");
                Inspect(fixture.Probe, cell.Position, settings, footOffset, "CLONE", report);
                Scene original = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var owner = new GameObject("Cell diagnostic probe");
                    SceneManager.MoveGameObjectToScene(owner, original);
                    Physics.SyncTransforms();
                    Inspect(owner.transform, cell.Position, settings, footOffset, "ORIGINAL", report);
                }
                finally
                {
                    EditorSceneManager.ClosePreviewScene(original);
                }
            }
            Directory.CreateDirectory("Logs");
            string output = Path.GetFullPath($"Logs/MicroMovementCell-{coordinate.x}-{coordinate.y}.txt");
            File.WriteAllText(output, report.ToString());
            Debug.Log(report + "\nReport=" + output);
        }

        /// <summary>
        /// 実モーターの投影結果と、その直前のRaycast・OverlapCapsuleを比較します。
        /// </summary>
        private static void Inspect(Transform owner, Vector3 position, MicroTraversalSettings settings,
            float footOffset, string label, StringBuilder report)
        {
            PhysicsScene physics = owner.gameObject.scene.GetPhysicsScene();
            var motor = new MicroTraversalMotor(settings, owner, footOffset);
            report.AppendLine($"{label}: TryProject={motor.TryProject(position, out Vector3 projected)}, Projected={projected:F6}");
            var hits = new RaycastHit[256];
            int count = physics.Raycast(position + Vector3.up * settings.SurfaceProbeRange, Vector3.down,
                hits, settings.SurfaceProbeRange * 2.0f, settings.TerrainLayers, QueryTriggerInteraction.Collide);
            report.AppendLine($"{label}: RayHitCount={count}");
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = hits[index];
                report.AppendLine($"Hit: {GetPath(hit.collider.transform)}, point={hit.point:F6}, normal={hit.normal:F6}, " +
                    $"bounds={hit.collider.bounds}, trigger={hit.collider.isTrigger}");
                float lift = settings.Radius * (1.0f / Mathf.Max(0.01f, hit.normal.y) - 1.0f);
                Vector3 feet = hit.point + Vector3.up * (lift + settings.Skin * 2.0f);
                float height = Mathf.Max(settings.BodyHeight, footOffset * 2.0f);
                float maximumLift = settings.GetStepHeight(height) + settings.Skin;
                for (int step = 0; step <= 8; step++)
                {
                    Vector3 candidate = feet + Vector3.up * (maximumLift * step / 8.0f);
                    var overlaps = new Collider[256];
                    int overlapCount = physics.OverlapCapsule(candidate + Vector3.up * settings.Radius,
                        candidate + Vector3.up * (height - settings.Radius), settings.Radius, overlaps,
                        settings.TerrainLayers, QueryTriggerInteraction.Collide);
                    report.AppendLine($"  Lift={candidate.y - hit.point.y:F6}, overlaps={overlapCount}");
                    for (int overlap = 0; overlap < overlapCount; overlap++)
                    {
                        Vector3 center = candidate + Vector3.up * (height * 0.5f);
                        Vector3 closest = overlaps[overlap].ClosestPoint(center);
                        report.AppendLine($"    Blocker={GetPath(overlaps[overlap].transform)}, bounds={overlaps[overlap].bounds}, " +
                            $"closest={closest:F6}, horizontalDistance={Vector2.Distance(new Vector2(center.x, center.z), new Vector2(closest.x, closest.z)):F6}");
                    }
                }
            }
            foreach (Vector3 offset in new[] { Vector3.left * 0.1f, Vector3.right * 0.1f, Vector3.forward * 0.1f, Vector3.back * 0.1f,
                Vector3.left * 0.5f, Vector3.forward * 0.5f, (Vector3.left + Vector3.forward) * 0.5f })
            {
                report.AppendLine($"Offset={offset:F3}: TryProject={motor.TryProject(position + offset, out Vector3 sample)}, Projected={sample:F6}");
            }
        }

        /// <summary>
        /// 同名の地形を区別するため、親を含む名前を取得します。
        /// </summary>
        private static string GetPath(Transform transform)
        {
            return transform.parent == null ? transform.name : GetPath(transform.parent) + "/" + transform.name;
        }
    }
}
