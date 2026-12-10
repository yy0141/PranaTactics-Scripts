using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 画像の「ね」列19〜20行に対応する実戦地形から基準寸法を読み取ります。
    /// </summary>
    internal static class UrbanBuildingReference
    {
        /// <summary>
        /// 対戦シーンを別のプレビューへ読み込み、床高と輪郭の外接寸法を測定します。
        /// </summary>
        internal static Bounds Measure(out float cellSize, out string report)
        {
            BoardData data = AssetDatabase.LoadAssetAtPath<BoardData>("Assets/Datas/BoardAssets/BoardData.asset");
            if (data == null)
            {
                throw new InvalidOperationException("基準のBoardDataが見つかりません。");
            }
            JObject map = JObject.Parse(data.BoardJson.text);
            if (map["39"]?[23]?.Value<int>() != 1 || map["41"]?[23]?.Value<int>() != 1)
            {
                throw new InvalidOperationException("基準座標(24,39)/(24,41)の高さ1を確認できません。");
            }
            cellSize = BoardCellGeometry.CellsToDistance(1, data.Scale);
            if (File.Exists(UrbanBattleMapGenerator.k_Source))
            {
                UrbanMapSnapshot snapshot = JsonUtility.FromJson<UrbanMapSnapshot>(File.ReadAllText(UrbanBattleMapGenerator.k_Source));
                UrbanMapBuilding garage = snapshot.Buildings.Single(building => building.Id == "Right-Half/Build19");
                report = $"保存済みの元地形: {garage.Id}, size={garage.Size:F5}, Cell size={cellSize:F5}\n";
                return new Bounds(new Vector3(garage.Center.x, (garage.RoofHeight + garage.BaseHeight) * .5f,
                    garage.Center.y), garage.Size);
            }
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/InGameScene.unity");
            try
            {
                Physics.SyncTransforms();
                PhysicsScene physics = scene.GetPhysicsScene();
                Vector3 a = Position(data, 24, 39);
                Vector3 b = Position(data, 24, 41);
                int layer = LayerMask.GetMask("Wall");
                if (!physics.Raycast(a + Vector3.up * 300, Vector3.down, out RaycastHit first, 600, layer) ||
                    !physics.Raycast(b + Vector3.up * 300, Vector3.down, out RaycastHit second, 600, layer) ||
                    first.collider != second.collider)
                {
                    throw new InvalidOperationException("基準の2マスで同じ建物の屋根を取得できません。");
                }
                Bounds bounds = first.collider.bounds;
                if (bounds.size.x <= 0 || bounds.size.z <= 0 || bounds.size.y <= 0)
                {
                    throw new InvalidOperationException("基準建物の寸法が不正です。");
                }
                report = $"画像: ね19〜20 / 論理座標: (24,39),(24,41)\n" +
                    $"Source: {first.collider.transform.parent?.name}/{first.collider.name}\n" +
                    $"Bounds: center={bounds.center:F5}, size={bounds.size:F5}\n" +
                    $"Roof Y: {first.point.y:F5}, {second.point.y:F5}; Cell size={cellSize:F5}\n" +
                    "既存マップ・Unit Prefabは変更していません。\n";
                return bounds;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// JSONの1始まり座標を既存ボードと同じ位置へ変換します。
        /// </summary>
        private static Vector3 Position(BoardData data, int x, int y)
        {
            return new Vector3(-BoardCellGeometry.GetHorizontalSpacing(data.Scale) * (x - 1), 0,
                -BoardCellGeometry.GetVerticalSpacing(data.Scale) * (y - 1));
        }
    }
}
