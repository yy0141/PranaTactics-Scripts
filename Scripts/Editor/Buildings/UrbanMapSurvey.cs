using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.SceneManagement;

using PranaTactics.Board;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 既存対戦マップの実形状と論理マスを対応付けた読み取り専用の調査を行います。
    /// </summary>
    internal static class UrbanMapSurvey
    {
        /// <summary>
        /// 対戦用シーンの保存先です。
        /// </summary>
        internal const string k_ScenePath = "Assets/Scenes/InGameScene.unity";

        /// <summary>
        /// 現在のマップを調査してJSONへ保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Survey Battle Map")]
        internal static void Survey()
        {
            UrbanMapSnapshot snapshot = Capture();
            Directory.CreateDirectory("Documentation");
            File.WriteAllText("Documentation/UrbanMapSurvey.json", JsonUtility.ToJson(snapshot, true));
            Debug.Log($"[Urban map survey] 建物候補={snapshot.Buildings.Count}, マス={snapshot.Cells.Count}, " +
                $"中心={snapshot.Center}, 床上面={snapshot.GroundHeight}, 床={string.Join(",", snapshot.GroundNames)}");
        }

        /// <summary>
        /// 元のシーンを変更せず、建物外周と各マスが接地するColliderを取得します。
        /// </summary>
        internal static UrbanMapSnapshot Capture()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(k_ScenePath);
            try
            {
                var result = new UrbanMapSnapshot();
                BoardData data = AssetDatabase.LoadAssetAtPath<BoardData>("Assets/Datas/BoardAssets/BoardData.asset");
                result.CellSize = BoardCellGeometry.CellsToDistance(1, data.Scale);
                JObject rows = JObject.Parse(data.BoardJson.text);
                result.Width = ((JArray)rows["1"]).Count;
                result.Height = rows.Count;
                result.Center = new Vector2(-BoardCellGeometry.GetHorizontalSpacing(data.Scale) * (result.Width - 1) * 0.5f,
                    -BoardCellGeometry.GetVerticalSpacing(data.Scale) * (result.Height - 1) * 0.5f);
                Transform buildingRoot = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Single(transform => transform.name == "Buildings");
                var sources = new Dictionary<Collider, UrbanMapBuilding>();
                foreach (PolyShape shape in buildingRoot.GetComponentsInChildren<PolyShape>())
                {
                    Collider collider = shape.GetComponent<Collider>();
                    if (collider == null || !collider.enabled || !shape.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    Bounds bounds = collider.bounds;
                    if (bounds.size.y < 3)
                    {
                        result.GroundNames.Add(GetPath(shape.transform, buildingRoot));
                        result.GroundHeight = Mathf.Max(result.GroundHeight, bounds.max.y);
                        continue;
                    }
                    var building = new UrbanMapBuilding
                    {
                        Id = GetPath(shape.transform, buildingRoot),
                        Center = new Vector2(bounds.center.x, bounds.center.z),
                        Size = bounds.size,
                        BaseHeight = bounds.min.y,
                        RoofHeight = bounds.max.y,
                        Polygon = shape.controlPoints.Select(point => shape.transform.TransformPoint(point))
                            .Select(point => new Vector2(point.x, point.z)).ToArray()
                    };
                    float[] sourceHeights = { 20, 30, 60, 90, 130 };
                    building.Level = Array.IndexOf(sourceHeights,
                        sourceHeights.OrderBy(value => Mathf.Abs(value - bounds.size.y)).First()) + 1;
                    sources.Add(collider, building);
                    result.Buildings.Add(building);
                }
                Physics.SyncTransforms();
                PhysicsScene physics = scene.GetPhysicsScene();
                for (int y = 1; y <= result.Height; y++)
                {
                    JArray row = (JArray)rows[y.ToString()];
                    for (int x = 1; x <= result.Width; x++)
                    {
                        int level = row[x - 1].Value<int>();
                        if (level < 0)
                        {
                            continue;
                        }
                        Vector3 position = new Vector3(-BoardCellGeometry.GetHorizontalSpacing(data.Scale) * (x - 1), 0,
                            -BoardCellGeometry.GetVerticalSpacing(data.Scale) * (y - 1));
                        var cell = new UrbanMapCell { X = x, Y = y, Level = level, Position = position };
                        UrbanMapBuilding support = result.Buildings.Where(building => Contains(building.Polygon,
                            new Vector2(position.x, position.z))).OrderByDescending(building => building.RoofHeight).FirstOrDefault();
                        if (support != null)
                        {
                            cell.SurfaceHeight = support.RoofHeight;
                            cell.Source = support.Id;
                            support.Cells.Add(new Vector2Int(x, y));
                            result.Cells.Add(cell);
                            continue;
                        }
                        if (physics.Raycast(position + Vector3.up * 1000, Vector3.down, out RaycastHit hit,
                            2000, LayerMask.GetMask("Wall"), QueryTriggerInteraction.Ignore))
                        {
                            cell.SurfaceHeight = hit.point.y;
                            cell.Source = GetPath(hit.collider.transform, buildingRoot);
                            if (sources.TryGetValue(hit.collider, out UrbanMapBuilding building))
                            {
                                building.Cells.Add(new Vector2Int(x, y));
                                building.Level = Mathf.Max(building.Level, level);
                            }
                            if (level == 0)
                            {
                                result.GroundHeight = Mathf.Max(result.GroundHeight, hit.point.y);
                            }
                        }
                        result.Cells.Add(cell);
                    }
                }
                result.Buildings.Sort((left, right) => string.CompareOrdinal(left.Id, right.Id));
                return result;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// ワールド輪郭の内側かを判定します。
        /// </summary>
        internal static bool Contains(Vector2[] polygon, Vector2 point)
        {
            bool inside = false;
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>
        /// 元の建物ルートからの安定した相対パスを取得します。
        /// </summary>
        private static string GetPath(Transform transform, Transform root)
        {
            string path = transform.name;
            while (transform.parent != null && transform.parent != root)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }
    }

    /// <summary>
    /// マップの採寸結果を保存するDTOです。
    /// </summary>
    [Serializable]
    internal sealed class UrbanMapSnapshot
    {
        public int Width;
        public int Height;
        public float CellSize;
        public float GroundHeight;
        public Vector2 Center;
        public List<string> GroundNames = new();
        public List<UrbanMapBuilding> Buildings = new();
        public List<UrbanMapCell> Cells = new();
        public UrbanStreetRoute[] StreetRoutes;
    }

    internal enum UrbanStreetKind
    {
        Avenue,
        Local,
        Alley
    }

    /// <summary>
    /// マップ片側の道路中心線と舗装幅です。反対側は盤面中央で180度回転します。
    /// </summary>
    [Serializable]
    internal sealed class UrbanStreetRoute
    {
        public UrbanStreetKind Kind;
        public float Width;
        public Vector2[] Points;
    }

    /// <summary>
    /// 既存建物1棟のワールド輪郭と論理マスを保存するDTOです。
    /// </summary>
    [Serializable]
    internal sealed class UrbanMapBuilding
    {
        public string Id;
        public Vector2 Center;
        public Vector3 Size;
        public float BaseHeight;
        public float RoofHeight;
        public int Level;
        public Vector2[] Polygon;
        public List<Vector2Int> Cells = new();
        public int ReuseBuildingNumber;
        public float ReuseRotation;
    }

    /// <summary>
    /// 論理マスと実地形の対応を保存するDTOです。
    /// </summary>
    [Serializable]
    internal sealed class UrbanMapCell
    {
        public int X;
        public int Y;
        public int Level;
        public Vector3 Position;
        public float SurfaceHeight;
        public string Source;
    }
}
