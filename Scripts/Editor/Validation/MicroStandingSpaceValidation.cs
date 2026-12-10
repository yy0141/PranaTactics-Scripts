using System;

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 独立した実物理地形で立ち位置補正、補正距離制限、別屋上の拒否を検証します。
    /// </summary>
    public static class MicroStandingSpaceValidation
    {
        /// <summary>
        /// 壁まで0.03の支持面を再現し、同じ高さへの補正と通常移動による到着を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Micro Standing Space")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var owner = new GameObject("Standing space probe");
                SceneManager.MoveGameObjectToScene(owner, scene);
                BoxCollider floor = CreateBox(scene, "Low roof", new Vector3(0.0f, -0.5f, 0.0f), new Vector3(6, 1, 6));
                Vector3 inward = new Vector3(1, 0, -1).normalized;
                BoxCollider wall = CreateBox(scene, "Higher building", inward * 5.03f + Vector3.up * 5,
                    new Vector3(10, 10, 20));
                wall.transform.rotation = Quaternion.LookRotation(new Vector3(1, 0, 1));
                Physics.SyncTransforms();
                var settings = new MicroTraversalSettings();
                var query = new MicroTerrainQuery(settings, owner.transform, 1.0f);
                Check(!query.TrySurface(Vector3.zero, out _), "元の中心位置は壁に接触する必要があります。");
                Check(query.TryStandingSurface(Vector3.zero, out Vector3 feet), "同じ支持面の立ち位置を取得できません。");
                Check(Mathf.Abs(feet.y - settings.Skin * 2.0f) < 0.01f, "別の高さへ補正されました。");
                Check(Vector3.ProjectOnPlane(feet, Vector3.up).magnitude <= settings.StandingSearchRadius + 0.001f,
                    "補正範囲を超えました。");
                var limited = new MicroTerrainQuery(settings, owner.transform, 1.0f, 0.02f);
                Check(!limited.TryStandingSurface(Vector3.zero, out _), "マス寸法による補正上限が無視されました。");
                var motor = new MicroTraversalMotor(settings, owner.transform, 1.0f);
                Check(motor.TryProject(Vector3.zero, out Vector3 target), "モーターへ補正が反映されません。");
                Check(motor.TryPrepare(new Vector3(-2, 1, 2), target, Vector3.zero, 8.0f, 1.0f), "補正位置へ移動を開始できません。");
                for (int step = 0; step < 600 && !motor.IsComplete; step++)
                {
                    motor.Advance(1.0f / 60.0f, 8.0f, false);
                }
                Check(motor.IsComplete && Vector3.Distance(motor.Position, target) < 0.01f, "補正位置へ到着できません。");
                floor.size = new Vector3(0.02f, 1.0f, 0.02f);
                Physics.SyncTransforms();
                Check(!query.TryStandingSurface(Vector3.zero, out _), "低い支持面が狭い場合に高い別屋上へ補正されました。");
                Debug.Log("PASS: Micro standing position fallback, same surface/height, movement arrival, cell distance bound and rejection of a higher roof.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// Wallレイヤーの検証用コライダーを作成します。
        /// </summary>
        private static BoxCollider CreateBox(Scene scene, string name, Vector3 position, Vector3 size)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.layer = LayerMask.NameToLayer("Wall");
            root.transform.position = position;
            BoxCollider collider = root.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }

        /// <summary>
        /// 検証不成立を明確な失敗として報告します。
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
