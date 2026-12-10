using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 採寸済みの対戦マップを、点対称な市街地Prefabと接地高データへ変換します。
    /// </summary>
    internal static class UrbanBattleMapGenerator
    {
        /// <summary>
        /// 生成物の保存先です。
        /// </summary>
        internal const string k_Output = "Assets/Art/Buildings/Map/Generated";

        /// <summary>
        /// 元の輪郭を保存した、再生成用の固定入力です。
        /// </summary>
        internal const string k_Source = "Assets/Art/Buildings/Map/SourceMap.json";

        /// <summary>
        /// 対戦マップ用のボット以外のミクロモデルに適用するスケールです。
        /// </summary>
        private const float k_MicroModelScale = 1.75f;

        /// <summary>
        /// 保存済みの採寸結果から対戦マップを再生成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Generate Symmetric Battle City")]
        internal static void Generate()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Playモードを終了してから生成してください。");
            }
            Scene loaded = SceneManager.GetSceneByPath(UrbanMapSurvey.k_ScenePath);
            if (loaded.IsValid() && loaded.isDirty)
            {
                throw new InvalidOperationException("対戦シーンの未保存の変更を保存してから生成してください。");
            }
            UrbanMapSnapshot source = JsonUtility.FromJson<UrbanMapSnapshot>(File.ReadAllText(k_Source));
            if (source.Buildings.Count != 90 || source.Cells.Count != 1260)
            {
                throw new InvalidOperationException("採寸した盤面の棟数・マス数が変わっています。対応を再確認してください。");
            }
            Directory.CreateDirectory(k_Output);
            AssetDatabase.Refresh();
            Scene preview = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Buildings");
            SceneManager.MoveGameObjectToScene(root, preview);
            try
            {
                foreach (UrbanMapBuilding building in source.Buildings.Where(b => b.Id.StartsWith("Left-half/")))
                {
                    int number = int.Parse(building.Id.Split(new[] { "Build" }, StringSplitOptions.None).Last());
                    EditorUtility.DisplayProgressBar("市街地生成", $"建物 {number}/45", number / 50f);
                    GameObject prefab = UrbanMapBuildingGenerator.Generate(building, number);
                    Vector2 reflected = source.Center * 2 - building.Center;
                    foreach (bool opposite in new[] { false, true })
                    {
                        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview);
                        instance.transform.SetParent(root.transform, false);
                        Vector2 position = opposite ? reflected : building.Center;
                        instance.transform.position = new Vector3(position.x, source.GroundHeight, position.y);
                        instance.transform.rotation = Quaternion.Euler(0, opposite ? 180 : 0, 0);
                        instance.name = $"{(opposite ? "Right" : "Left")}_{number:00}_{prefab.name}";
                    }
                }
                Transform streets = new GameObject("Streets").transform;
                streets.SetParent(root.transform, false);
                EditorUtility.DisplayProgressBar("市街地生成", "道路・歩道・縁石・標示", .92f);
                UrbanMapStreets.Build(source, streets, k_Output);
                Physics.SyncTransforms();
                ValidateSymmetry(root, source);
                BoardData board = AssetDatabase.LoadAssetAtPath<BoardData>("Assets/Datas/BoardAssets/BoardData.asset");
                BakeSurfaces(root, source, board, $"{k_Output}/BattleSurfaces.asset");
                PrefabUtility.SaveAsPrefabAsset(root, $"{k_Output}/UrbanBattleMap.prefab");
                SaveMapProjection(root);
                SavePreview(root, source);
                int units = ScaleUnits();
                AssetDatabase.SaveAssets();
                File.WriteAllText("Documentation/UrbanBattleMapGeneration.txt",
                    $"Buildings=90, matched symmetric pairs=45\nCenter={source.Center:F6}\n" +
                    $"CellSize={source.CellSize:F6}, MicroModelScale={k_MicroModelScale:G}, UnitPrefabs={units}\n" +
                    "Logical levels=0..5 (unchanged), physical surfaces baked=1260\n" +
                    "Paired prefab, materials, scale and rotation validated.\n");
                Debug.Log($"[Urban city] 90棟・45組の点対称ペアを対戦シーンに反映。接地高1260マス、Unit={units}。移動検証を実行してください。");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        /// <summary>
        /// 論理座標を元のボードと同じワールドXZへ変換します。
        /// </summary>
        internal static Vector2 CellPosition(Vector2Int coordinate)
        {
            return new Vector2(-BoardCellGeometry.GetHorizontalSpacing(10) * (coordinate.x - 1),
                -BoardCellGeometry.GetVerticalSpacing(10) * (coordinate.y - 1));
        }

        /// <summary>
        /// 対のPrefab・位置・回転・スケールが一致することを、保存前に検証します。
        /// </summary>
        private static void ValidateSymmetry(GameObject root, UrbanMapSnapshot source)
        {
            foreach (Transform left in root.transform)
            {
                if (!left.name.StartsWith("Left_"))
                {
                    continue;
                }
                Transform right = root.transform.Find("Right_" + left.name.Substring(5));
                Vector3 sum = left.position + right.position;
                if (Mathf.Abs(sum.x - source.Center.x * 2) > .001f ||
                    Mathf.Abs(sum.z - source.Center.y * 2) > .001f ||
                    PrefabUtility.GetCorrespondingObjectFromSource(left.gameObject) != PrefabUtility.GetCorrespondingObjectFromSource(right.gameObject) ||
                    left.localScale != right.localScale || Quaternion.Angle(left.rotation * Quaternion.Euler(0, 180, 0), right.rotation) > .001f)
                {
                    throw new InvalidOperationException($"点対称ペアが不一致です: {left.name}");
                }
            }
        }

        /// <summary>
        /// 各セル中心の実際の衝突面を採寸し、段数と独立した高さとして保存します。
        /// </summary>
        internal static void BakeSurfaces(GameObject root, UrbanMapSnapshot source, BoardData data, string path)
        {
            var heights = Enumerable.Repeat(-1f, source.Width * source.Height).ToArray();
            Collider[] colliders = root.GetComponentsInChildren<Collider>();
            foreach (UrbanMapCell cell in source.Cells)
            {
                var ray = new Ray(cell.Position + Vector3.up * 300, Vector3.down);
                float height = -1;
                foreach (Collider collider in colliders)
                {
                    if (collider.Raycast(ray, out RaycastHit hit, 400))
                    {
                        height = Mathf.Max(height, hit.point.y);
                    }
                }
                if (height < 0 || (cell.Level > 0 && height < 5))
                {
                    throw new InvalidOperationException($"建物の接地面がありません: ({cell.X},{cell.Y}), 段数={cell.Level}, 高さ={height}");
                }
                heights[(cell.Y - 1) * source.Width + cell.X - 1] = height;
            }
            foreach (UrbanMapCell cell in source.Cells)
            {
                int index = (cell.Y - 1) * source.Width + cell.X - 1;
                int opposite = (source.Height - cell.Y) * source.Width + source.Width - cell.X;
                if (Mathf.Abs(heights[index] - heights[opposite]) > .02f)
                {
                    throw new InvalidOperationException($"接地高が点対称ではありません: ({cell.X},{cell.Y}) = {heights[index]} / {heights[opposite]}");
                }
            }
            BoardSurfaceData asset = AssetDatabase.LoadAssetAtPath<BoardSurfaceData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BoardSurfaceData>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("_boardJson").objectReferenceValue = data.BoardJson;
            serialized.FindProperty("_width").intValue = source.Width;
            SerializedProperty values = serialized.FindProperty("_heights");
            values.arraySize = heights.Length;
            for (int index = 0; index < heights.Length; index++)
            {
                values.GetArrayElementAtIndex(index).floatValue = heights[index];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var board = new SerializedObject(data);
            board.FindProperty("_surfaceData").objectReferenceValue = asset;
            board.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 現在のフィールド定義が参照する地図用Prefabを再生成します。
        /// </summary>
        internal static GameObject SaveMapProjection(GameObject terrain,
            string path = k_Output + "/UrbanBattleMapProjection.prefab", Mesh neighborhoodMapMarkings = null)
        {
            var projection = new GameObject("Map-Buildings");
            SceneManager.MoveGameObjectToScene(projection, terrain.scene);
            try
            {
                foreach (Transform building in terrain.transform)
                {
                    if (building.name == "Streets")
                    {
                        foreach (MeshFilter road in building.GetComponentsInChildren<MeshFilter>())
                        {
                            CopyProjection(road, projection.transform, neighborhoodMapMarkings);
                        }
                        continue;
                    }

                    MeshFilter roof = building.Find("Visuals/Roof").GetComponent<MeshFilter>();
                    CopyProjection(roof, projection.transform);
                }

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(projection, path);
                if (prefab == null)
                {
                    throw new InvalidOperationException("地図用Prefabを保存できません。");
                }
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(projection);
            }
        }

        /// <summary>
        /// マクロ表示では一棟一面として扱えるよう、屋根だけを複製します。
        /// </summary>
        private static void CopyProjection(MeshFilter source, Transform parent, Mesh neighborhoodMapMarkings = null)
        {
            var copy = new GameObject(source.transform.parent.parent.name + "_" + source.name, typeof(MeshFilter), typeof(MeshRenderer));
            copy.layer = LayerMask.NameToLayer("Wall");
            copy.transform.SetParent(parent, false);
            copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            copy.transform.localScale = source.transform.lossyScale;
            copy.GetComponent<MeshFilter>().sharedMesh = source.name == "RoadMarkings" && neighborhoodMapMarkings != null
                ? neighborhoodMapMarkings
                : source.sharedMesh;
            Material material = source.GetComponent<MeshRenderer>().sharedMaterial;
            if (neighborhoodMapMarkings == null && source.name.StartsWith("Road"))
            {
                string path = $"{k_Output}/{source.name}.mat";
                Material road = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (road == null)
                {
                    road = new Material(material);
                    AssetDatabase.CreateAsset(road, path);
                }
                material = road;
            }
            copy.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>
        /// ボット以外のUnit Prefabのミクロ用3Dモデルを指定のスケールに揃えます。
        /// </summary>
        private static int ScaleUnits()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/Model" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == "Bot")
                {
                    continue;
                }

                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    MicroUnitBehavior micro = contents.GetComponentInChildren<MicroUnitBehavior>(true);
                    if (micro == null || micro.Model == null)
                    {
                        continue;
                    }
                    Transform model = micro.Model.transform;
                    Camera camera = micro.UnitCamera;
                    if (camera != null && !camera.transform.IsChildOf(model) && model.localScale.y > 0.0f)
                    {
                        Vector3 cameraPosition = camera.transform.localPosition;
                        cameraPosition.y *= k_MicroModelScale / model.localScale.y;
                        camera.transform.localPosition = cameraPosition;
                    }
                    model.localScale = Vector3.one * k_MicroModelScale;
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                    count++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
            return count;
        }

        /// <summary>
        /// 俯瞰と斜め上からの画像を保存します。
        /// </summary>
        private static void SavePreview(GameObject root, UrbanMapSnapshot source)
        {
            Directory.CreateDirectory("Documentation/Previews");
            var preview = new PreviewRenderUtility();
            try
            {
                GameObject clone = UnityEngine.Object.Instantiate(root);
                preview.AddSingleGO(clone);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 230;
                preview.camera.farClipPlane = 2000;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(.12f, .15f, .18f);
                preview.ambientColor = new Color(.55f, .58f, .62f);
                preview.lights[0].intensity = 1.2f;
                preview.lights[0].transform.rotation = Quaternion.Euler(50, -30, 0);
                foreach (bool top in new[] { true, false })
                {
                    Vector3 target = new Vector3(source.Center.x, 15, source.Center.y);
                    preview.camera.transform.position = target + (top ? new Vector3(0, 700, 0) : new Vector3(-350, 500, -450));
                    preview.camera.transform.LookAt(target, top ? Vector3.forward : Vector3.up);
                    preview.BeginStaticPreview(new Rect(0, 0, 1600, 1600));
                    preview.Render(true);
                    Texture2D texture = preview.EndStaticPreview();
                    File.WriteAllBytes($"Documentation/Previews/UrbanBattleMap{(top ? "Top" : "Perspective")}.png", texture.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            finally
            {
                preview.Cleanup();
            }
        }
    }
}
