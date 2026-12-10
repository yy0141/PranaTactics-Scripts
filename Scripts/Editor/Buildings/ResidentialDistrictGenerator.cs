using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;
using PranaTactics.Editor.Validation;
using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 住宅街の盤面と建物輪郭から、独立した対戦フィールドを生成します。
    /// </summary>
    internal static class ResidentialDistrictGenerator
    {
        /// <summary>
        /// 盤面設定とフィールド定義の保存先です。
        /// </summary>
        private const string k_BoardFolder = "Assets/Datas/BoardAssets";

        /// <summary>
        /// 路地環状区のアセット名に使用する接頭辞です。
        /// </summary>
        private const string k_ResidentialDistrict = "ResidentialDistrict";

        /// <summary>
        /// 添付の配置図から作成した住宅街のアセット名に使用する接頭辞です。
        /// </summary>
        private const string k_SketchNeighborhood = "SketchNeighborhood";

        /// <summary>
        /// 盤面・地形・地図投影・接地高を生成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Generate Residential District")]
        internal static void Generate()
        {
            GenerateField(k_ResidentialDistrict);
        }

        /// <summary>
        /// 配置図の輪郭を使った点対称の住宅街を生成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Generate Sketch Neighborhood")]
        internal static void GenerateSketchNeighborhood()
        {
            GenerateField(k_SketchNeighborhood);
        }

        /// <summary>
        /// 指定した配置データから地形とフィールド定義を生成します。
        /// </summary>
        private static void GenerateField(string fieldName)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Playモードを終了してから生成してください。");
            }

            string output = $"{UrbanBattleMapGenerator.k_Output}/{fieldName}";
            TextAsset layout = AssetDatabase.LoadAssetAtPath<TextAsset>($"{k_BoardFolder}/{fieldName}Layout.json");
            BoardData board = CreateBoard(layout, fieldName);
            UrbanMapSnapshot source = ReadLayout(board, fieldName);
            Directory.CreateDirectory(output);
            AssetDatabase.Refresh();
            Scene preview = EditorSceneManager.NewPreviewScene();
            var terrain = new GameObject($"{fieldName}Terrain");
            SceneManager.MoveGameObjectToScene(terrain, preview);
            try
            {
                BuildTerrain(terrain, source, output);
                Physics.SyncTransforms();
                UrbanBattleMapGenerator.BakeSurfaces(terrain, source, board, $"{output}/Surfaces.asset");
                GameObject terrainPrefab = PrefabUtility.SaveAsPrefabAsset(terrain, $"{output}/Terrain.prefab");
                GameObject projectionPrefab = SaveProjection(terrain, source, output);
                if (terrainPrefab == null)
                {
                    throw new InvalidOperationException($"{fieldName}の地形Prefabを保存できませんでした。");
                }
                FieldDefinition field = SaveField(board, terrainPrefab, projectionPrefab, fieldName);
                AssetDatabase.SaveAssets();
                Debug.Log($"[{fieldName}] {source.Cells.Count}マス、{source.Buildings.Count * 2}棟を生成しました。", field);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        /// <summary>
        /// 既存の建物を使い、道路、地図投影、接地高だけを更新します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Refresh Sketch Neighborhood Streets")]
        internal static void RefreshSketchNeighborhoodStreets()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Playモードを終了してから道路を更新してください。");
            }

            FieldDefinition field = AssetDatabase.LoadAssetAtPath<FieldDefinition>($"{k_BoardFolder}/{k_SketchNeighborhood}Field.asset");
            if (field == null || field.BoardData == null || field.TerrainPrefab == null)
            {
                throw new InvalidOperationException($"{k_SketchNeighborhood}を先に生成してください。");
            }

            string output = $"{UrbanBattleMapGenerator.k_Output}/{k_SketchNeighborhood}";
            string terrainPath = AssetDatabase.GetAssetPath(field.TerrainPrefab);
            UrbanMapSnapshot source = ReadLayout(field.BoardData, k_SketchNeighborhood);
            GameObject terrain = PrefabUtility.LoadPrefabContents(terrainPath);
            try
            {
                Transform oldStreets = terrain.transform.Find("Streets");
                if (oldStreets == null)
                {
                    throw new InvalidOperationException("道路を更新するためのStreetsオブジェクトがありません。");
                }
                UnityEngine.Object.DestroyImmediate(oldStreets.gameObject);
                BuildStreets(terrain, source, output);
                Physics.SyncTransforms();
                UrbanBattleMapGenerator.BakeSurfaces(terrain, source, field.BoardData, $"{output}/Surfaces.asset");
                GameObject terrainPrefab = PrefabUtility.SaveAsPrefabAsset(terrain, terrainPath);
                if (terrainPrefab == null)
                {
                    throw new InvalidOperationException("道路を更新した地形Prefabを保存できませんでした。");
                }
                GameObject projection = SaveProjection(terrain, source, output);
                SaveField(field.BoardData, terrainPrefab, projection, k_SketchNeighborhood);
                AssetDatabase.SaveAssets();
                Debug.Log($"[{k_SketchNeighborhood}] 道路・地図・接地高を更新しました。", field);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(terrain);
            }
        }

        /// <summary>
        /// 独立した物理シーンで、通常Unitが通れる隣接移動を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Validate Residential District")]
        internal static void ValidateMovement()
        {
            ValidateMovement(k_ResidentialDistrict);
        }

        /// <summary>
        /// 配置図を使った住宅街の隣接移動を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Validate Sketch Neighborhood")]
        internal static void ValidateSketchNeighborhood()
        {
            ValidateMovement(k_SketchNeighborhood);
        }

        /// <summary>
        /// 指定したフィールドに対し、通常Unitの移動結果を記録します。
        /// </summary>
        private static void ValidateMovement(string fieldName)
        {
            FieldDefinition field = AssetDatabase.LoadAssetAtPath<FieldDefinition>($"{k_BoardFolder}/{fieldName}Field.asset");
            if (field == null)
            {
                throw new InvalidOperationException($"{fieldName}を先に生成してください。");
            }
            using var fixture = new MicroBattleMapFixture(UrbanMapSurvey.k_ScenePath, LayerMask.GetMask("Wall"), field);
            using var scan = new MicroBoardMovementScan(fixture.Cells, fixture.GetNeighbors,
                fixture.Probe, new MicroTraversalSettings(), 3.0f, 20, 2, 2, 2,
                1f / 60, 8, $"Temp/{fieldName}Movement.csv");
            while (scan.MoveNext())
            {
            }
            Debug.Log($"[{fieldName}] 移動検証 Total={scan.Total}, Passed={scan.Passed}, " +
                $"Recovered={scan.Recovered}, Failed={scan.Failed}, Skipped={scan.Skipped}");
        }

        /// <summary>
        /// 既存のセルPrefabとスケールを使い、盤面JSONを専用アセットへ設定します。
        /// </summary>
        private static BoardData CreateBoard(TextAsset layout, string fieldName)
        {
            string path = $"{k_BoardFolder}/{fieldName}BoardData.asset";
            BoardData template = AssetDatabase.LoadAssetAtPath<BoardData>($"{k_BoardFolder}/BoardData.asset");
            if (layout == null || template == null)
            {
                throw new InvalidOperationException("盤面JSONまたは元のBoardDataがありません。");
            }
            BoardData board = AssetDatabase.LoadAssetAtPath<BoardData>(path);
            if (board == null)
            {
                board = UnityEngine.Object.Instantiate(template);
                AssetDatabase.CreateAsset(board, path);
            }
            var settings = new SerializedObject(board);
            settings.FindProperty("_boardJson").objectReferenceValue = layout;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return board;
        }

        /// <summary>
        /// 輪郭と同じ座標系で全セルのワールド座標を構成します。
        /// </summary>
        private static UrbanMapSnapshot ReadLayout(BoardData board, string fieldName)
        {
            string footprints = $"Assets/Art/Buildings/Map/{fieldName}Footprints.json";
            UrbanMapSnapshot source = JsonUtility.FromJson<UrbanMapSnapshot>(File.ReadAllText(footprints));
            JObject rows = JObject.Parse(board.BoardJson.text);
            source.Height = rows.Count;
            source.Width = ((JArray)rows["1"]).Count;
            float stepX = -BoardCellGeometry.GetHorizontalSpacing(board.Scale);
            float stepZ = -BoardCellGeometry.GetVerticalSpacing(board.Scale);
            source.CellSize = 2 * stepZ;
            source.Center = new Vector2(stepX * (source.Width - 1) * .5f, stepZ * (source.Height - 1) * .5f);
            source.GroundHeight = .35f;
            for (int y = 1; y <= source.Height; y++)
            {
                var row = (JArray)rows[y.ToString()];
                for (int x = 1; x <= source.Width; x++)
                {
                    int level = row[x - 1].Value<int>();
                    if (level < 0)
                    {
                        continue;
                    }
                    source.Cells.Add(new UrbanMapCell
                    {
                        X = x,
                        Y = y,
                        Level = level,
                        Position = new Vector3(stepX * (x - 1), 0, stepZ * (y - 1))
                    });
                }
            }
            return source;
        }

        /// <summary>
        /// 同じ建物Prefabを180度回転して配置し、中央の道路を作成します。
        /// </summary>
        private static void BuildTerrain(GameObject terrain, UrbanMapSnapshot source, string output)
        {
            for (int index = 0; index < source.Buildings.Count; index++)
            {
                UrbanMapBuilding building = source.Buildings[index];
                EditorUtility.DisplayProgressBar(terrain.name, $"建物 {index + 1}/{source.Buildings.Count}",
                    (float)index / source.Buildings.Count);
                GameObject prefab = building.ReuseBuildingNumber > 0
                    ? AssetDatabase.LoadAssetAtPath<GameObject>(
                        $"{UrbanBattleMapGenerator.k_Output}/Building{building.ReuseBuildingNumber:00}/Building.prefab")
                    : UrbanMapBuildingGenerator.Generate(building, index + 1, output);
                if (prefab == null)
                {
                    throw new InvalidOperationException($"再利用する建物Prefabがありません: {building.ReuseBuildingNumber}");
                }
                for (int side = 0; side < 2; side++)
                {
                    bool opposite = side == 1;
                    Vector2 position = opposite ? source.Center * 2 - building.Center : building.Center;
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, terrain.scene);
                    instance.transform.SetParent(terrain.transform, false);
                    instance.transform.SetPositionAndRotation(new Vector3(position.x, source.GroundHeight, position.y),
                        Quaternion.Euler(0, building.ReuseRotation + (opposite ? 180 : 0), 0));
                    instance.name = $"Building_{index + 1:00}_{side}";
                }
            }
            BuildStreets(terrain, source, output);
            int wall = LayerMask.NameToLayer("Wall");
            foreach (Transform part in terrain.GetComponentsInChildren<Transform>())
            {
                part.gameObject.layer = wall;
            }
        }

        /// <summary>
        /// 専用の地形シーンへ道路を生成し、対戦の地形レイヤーを設定します。
        /// </summary>
        private static void BuildStreets(GameObject terrain, UrbanMapSnapshot source, string output)
        {
            var streets = new GameObject("Streets");
            SceneManager.MoveGameObjectToScene(streets, terrain.scene);
            streets.transform.SetParent(terrain.transform, false);
            UrbanMapStreets.Build(source, streets.transform, output);
            int wall = LayerMask.NameToLayer("Wall");
            foreach (Transform part in streets.GetComponentsInChildren<Transform>())
            {
                part.gameObject.layer = wall;
            }
        }

        /// <summary>
        /// 地図専用の道路標示を生成し、地形から表示用Prefabを保存します。
        /// </summary>
        private static GameObject SaveProjection(GameObject terrain, UrbanMapSnapshot source, string output)
        {
            Mesh markings = UrbanMapStreets.SaveMapMarkings(source, output);
            return UrbanBattleMapGenerator.SaveMapProjection(terrain, $"{output}/Projection.prefab", markings);
        }

        /// <summary>
        /// 地形と地図の生成が完了してから、対戦フィールド定義へ参照を設定します。
        /// </summary>
        private static FieldDefinition SaveField(BoardData board, GameObject terrain, GameObject projection, string fieldName)
        {
            string path = $"{k_BoardFolder}/{fieldName}Field.asset";
            FieldDefinition field = AssetDatabase.LoadAssetAtPath<FieldDefinition>(path);
            if (field == null)
            {
                field = ScriptableObject.CreateInstance<FieldDefinition>();
                AssetDatabase.CreateAsset(field, path);
            }
            var settings = new SerializedObject(field);
            settings.FindProperty("_boardData").objectReferenceValue = board;
            settings.FindProperty("_terrainPrefab").objectReferenceValue = terrain;
            settings.FindProperty("_mapProjectionPrefab").objectReferenceValue = projection;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return field;
        }
    }
}
