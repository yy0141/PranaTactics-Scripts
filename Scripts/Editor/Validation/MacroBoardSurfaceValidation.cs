using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実マップで都市地図、屋根領域、高さ切替と共有データの保持を検証します。
    /// </summary>
    public static class MacroBoardSurfaceValidation
    {
        /// <summary>
        /// 検証画像と結果の出力先です。
        /// </summary>
        private const string k_OutputDirectory = "output/MacroBoard/TacticalStyle";

        /// <summary>
        /// ゲームシーンを変更せず、独立したプレビューで描画と領域分割を検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Macro Board Surface %#F4")]
        public static void Run()
        {
            Directory.CreateDirectory(k_OutputDirectory);
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/InGameScene.unity");
            MacroBoardPresentation presentation = null;
            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                BoardManager board = roots.Select(root => root.GetComponentInChildren<BoardManager>(true))
                    .FirstOrDefault(component => component != null);
                FieldDefinition field = board != null ? board.Field : null;
                Check(field != null && field.BoardData != null && field.MapProjectionPrefab != null,
                    "対戦フィールドの盤面または地図Prefabが見つかりません。");
                foreach (Camera existing in roots.SelectMany(root => root.GetComponentsInChildren<Camera>(true)))
                {
                    existing.enabled = false;
                }
                var projection = (GameObject)PrefabUtility.InstantiatePrefab(field.MapProjectionPrefab, scene);
                Transform source = projection.transform;
                source.position = Vector3.right * 3000.0f;
                Dictionary<Vector2Int, HexCell> cells = CreateCells(scene, field.BoardData);
                HexCell sample = null;
                int raisedCount = 0;
                foreach (HexCell cell in cells.Values)
                {
                    sample ??= cell;
                    if (cell.GetFloor() > 0)
                    {
                        raisedCount++;
                    }
                }

                var ownedCoordinates = new HashSet<Vector2Int>();
                IReadOnlyList<IReadOnlyList<Vector2Int>> regions = MacroRoofRegions.Find(cells);
                foreach (IReadOnlyList<Vector2Int> region in regions)
                {
                    Check(region.Count > 0, "空の屋根領域です。");
                    Check(region.ContainsCoordinate(MacroRoofRegions.FindAnchor(region, cells)), "高さ表示が屋根の外です。");
                    int floor = cells[region[0]].GetFloor();
                    foreach (Vector2Int coordinate in region)
                    {
                        Check(cells[coordinate].GetFloor() == floor && ownedCoordinates.Add(coordinate),
                            "屋根領域の高さまたは所有権が不正です。");
                    }
                }

                Check(ownedCoordinates.Count == raisedCount && regions.Count < raisedCount,
                    "屋根領域の分割数が不正です。");
                ValidateRegionCases(scene);
                IReadOnlyList<MacroBuildingFootprint> buildings = GetBuildings(cells, source);
                Check(buildings.Count > regions.Count, "隣接する同じ高さの建物が統合されています。");
                int roofCount = source.GetComponentsInChildren<MeshFilter>()
                    .Count(filter => filter.name.EndsWith("_Roof", StringComparison.Ordinal));
                Check(buildings.Count == roofCount, "建物の欠落、または道路が屋根に含まれています。");
                MeshCollider collider = sample.GetComponent<MeshCollider>();
                Mesh sharedMesh = collider.sharedMesh;
                Vector3 scale = sample.transform.localScale;
                Material originalMaterial = sample.GetComponent<MeshRenderer>().sharedMaterial;
                var properties = new MaterialPropertyBlock();
                properties.SetFloat("_ValidationMarker", 0.75f);
                sample.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
                var owner = new GameObject("City Map Validation");
                SceneManager.MoveGameObjectToScene(owner, scene);
                presentation = owner.AddComponent<MacroBoardPresentation>();
                presentation.Initialize(cells, source, Vector3.left * 6000.0f);
                Check(!presentation.AreHeightsVisible && presentation.HeightLabelCount == buildings.Count,
                    "高さの初期表示またはラベル数が不正です。");
                ValidateBuildingLabels(presentation, buildings);
                Material routeMaterial = Resources.Load<Material>("UI/MovementPath");
                foreach (TMPro.TextMeshPro label in presentation.GetComponentsInChildren<TMPro.TextMeshPro>(true))
                {
                    Check(label.fontSharedMaterial.renderQueue > routeMaterial.renderQueue &&
                        label.renderer.sortingOrder > 1, "高さ数字が移動経路より前面に描画されません。");
                }
                sample.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
                Check(properties.GetFloat("_ValidationMarker") == 0.75f && collider.sharedMesh == sharedMesh &&
                    sample.transform.localScale == scale, "既存セルのデータが変更されています。");
                Check(originalMaterial != sample.GetComponent<MeshRenderer>().sharedMaterial,
                    "マクロ専用マテリアルが適用されていません。");
                MeshFilter roofs = owner.transform.Find("Macro City Map/Roofs").GetComponent<MeshFilter>();
                Check(roofs.sharedMesh.vertexCount > 0, "建物の投影に失敗しました。");
                Camera camera = CreateCamera(scene, cells);
                Render(camera, "city-map-height-off.png", presentation);
                presentation.ToggleHeights();
                Check(presentation.AreHeightsVisible, "高さ表示をオンにできません。");
                Render(camera, "city-map-height-on.png", presentation);
                camera.orthographicSize = 70.0f;
                camera.transform.position = new Vector3(-3150.0f, 700.0f, 240.0f);
                Render(camera, "city-map-detail.png", presentation);
                Render(camera, "city-map-zoomed-labels.png", presentation, 1440, 1600, 0.0f);
                Render(camera, "city-map-middle-labels.png", presentation, 1440, 1600, 0.5f);
                camera.orthographic = false;
                camera.fieldOfView = 55.0f;
                camera.transform.position = new Vector3(-3150.0f, 150.0f, 240.0f);
                Render(camera, "city-map-perspective-near.png", presentation);
                camera.transform.position += Vector3.up * 450.0f;
                camera.fieldOfView = 70.0f;
                Render(camera, "city-map-perspective-far.png", presentation);
                Render(camera, "city-map-1080p.png", presentation, 1920, 1080);
                Render(camera, "city-map-1440p.png", presentation, 2560, 1440);
                Render(camera, "city-map-2160p.png", presentation, 3840, 2160);
                Render(camera, "city-map-540p.png", presentation, 960, 540);
                ValidateBuildingLabels(presentation, buildings);
                presentation.ToggleHeights();
                Check(!presentation.AreHeightsVisible, "高さ表示をオフにできません。");
                presentation.ToggleHeights();
                presentation.Initialize(cells, source, Vector3.left * 6000.0f);
                Check(!presentation.AreHeightsVisible && presentation.HeightLabelCount == buildings.Count,
                    "再生成時に高さ表示がリセットされません。");
                Shader shader = Resources.Load<Material>("Rendering/Board/MacroUrbanSurface").shader;
                ValidateMapPresentation(scene, cells, source, buildings.Count);
                foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
                {
                    Check(message.severity != ShaderCompilerMessageSeverity.Error, message.message);
                }

                Shader lineShader = Resources.Load<Material>("Rendering/Board/MacroUrbanLines").shader;
                foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(lineShader))
                {
                    Check(message.severity != ShaderCompilerMessageSeverity.Error, message.message);
                }

                File.WriteAllText(Path.Combine(k_OutputDirectory, "validation.txt"),
                    $"PASS: {cells.Count} cells, {raisedCount} roof cells, {buildings.Count} buildings and labels. " +
                    "One height label per building including adjacent equal heights, centered roof placement, " +
                    "real scene building projection, shared style asset, fallback region partition, " +
                    "height toggle/default/reset, resolution-relative height at orthographic and perspective zoom/FOV, " +
                    "property block and collider preservation, shader and rendering, " +
                    "full map/minimap shared projection, camera-specific height labels and source rendering restoration, " +
                    "zoom-dependent label sizes, seamless minimap ground without hex lines and full-map grid restoration.");
                Debug.Log("Macro Board Surface validation passed.");
                presentation.Clear();
            }
            finally
            {
                presentation?.Clear();
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 共用マップの投影、元建物の描画復元と全体マップ専用の文字表示を検証します。
        /// </summary>
        private static void ValidateMapPresentation(Scene scene,
            IReadOnlyDictionary<Vector2Int, HexCell> macroCells, Transform source, int buildingCount)
        {
            var cells = new Dictionary<Vector2Int, HexCell>();
            foreach (KeyValuePair<Vector2Int, HexCell> entry in macroCells)
            {
                HexCell cell = UnityEngine.Object.Instantiate(entry.Value);
                SceneManager.MoveGameObjectToScene(cell.gameObject, scene);
                cell.transform.position += Vector3.right * 6000.0f;
                cell.SetFloor(entry.Value.GetFloor());
                cell.SetCoordinate(entry.Key.x, entry.Key.y);
                cells.Add(entry.Key, cell);
            }

            var previousStates = new Dictionary<Renderer, bool>();
            foreach (Renderer renderer in source.GetComponentsInChildren<Renderer>(true))
            {
                previousStates.Add(renderer, renderer.enabled);
            }

            var owner = new GameObject("Tactical City Validation");
            SceneManager.MoveGameObjectToScene(owner, scene);
            MacroBoardPresentation presentation = owner.AddComponent<MacroBoardPresentation>();
            Camera fullMap = CreateCamera(scene, cells);
            Camera minimap = CreateCamera(scene, cells);
            try
            {
                presentation.Initialize(cells, source, Vector3.zero, true, fullMap);
                Check(!presentation.AreHeightsVisible && presentation.HeightLabelCount == buildingCount,
                    "全体マップの高さ初期表示または投影建物数が不正です。");
                foreach (Renderer renderer in previousStates.Keys)
                {
                    Check(!renderer.enabled, "投影元の立体建物が平面地図へ重なっています。");
                }

                presentation.ToggleHeights();
                ValidateBuildingLabels(presentation, GetMapBuildings(cells, source));
                Render(fullMap, "full-map-height-on.png", presentation);
                Render(fullMap, "full-map-height-720p.png", presentation, 1280, 720);
                Render(fullMap, "full-map-height-1080p.png", presentation, 1920, 1080);
                Render(fullMap, "full-map-height-1440p.png", presentation, 2560, 1440);
                Render(fullMap, "full-map-height-2160p.png", presentation, 3840, 2160);
                foreach (TMPro.TextMeshPro label in presentation.GetComponentsInChildren<TMPro.TextMeshPro>())
                {
                    Check(!label.renderer.forceRenderingOff, "全体マップの高さ数字が非表示です。");
                }

                Render(minimap, "minimap-height-hidden.png", presentation);
                Render(minimap, "minimap-outline-128.png", presentation, 128, 128);
                Render(minimap, "minimap-outline-256.png", presentation, 256, 256);
                Render(minimap, "minimap-outline-512.png", presentation, 512, 512);
                Material lineMaterial = owner.transform.Find("Macro City Map/Roof Outlines and Details")
                    .GetComponent<Renderer>().sharedMaterial;
                MacroMapStyle style = Resources.Load<MacroMapStyle>("Rendering/Board/MacroMapStyle");
                Check(Mathf.Approximately(lineMaterial.GetFloat("_MinimumOutlinePixels"), style.MinimapOutlinePixelWidth),
                    "ミニマップの最小輪郭線幅が設定されていません。");
                Renderer frame = owner.transform.Find("Macro City Map/Board Frame").GetComponent<Renderer>();
                Check(frame.enabled && frame.GetComponent<MeshFilter>().sharedMesh.vertexCount == 4,
                    "ミニマップに地図の外枠が表示されません。");
                Material groundMaterial = cells.Values.First().GetComponent<Renderer>().sharedMaterial;
                Renderer underlay = owner.transform.Find("Macro City Map/Ground Underlay").GetComponent<Renderer>();
                Check(underlay.enabled && underlay.sharedMaterial == groundMaterial,
                    "ミニマップの地面の隙間を埋めるマテリアルが共有されていません。");
                Check(groundMaterial.GetFloat("_ShowGrid") == 0.0f, "ミニマップの地面にヘックス線が表示されます。");
                foreach (HexCell cell in cells.Values)
                {
                    Check(!cell.GetComponent<Renderer>().forceRenderingOff, "ミニマップの地面が非表示です。");
                }

                Material roofMaterial = owner.transform.Find("Macro City Map/Roofs").GetComponent<Renderer>().sharedMaterial;
                Check(roofMaterial.GetFloat("_ShowGrid") == 0.0f, "ミニマップの屋根へヘックス線が表示されます。");
                foreach (TMPro.TextMeshPro label in presentation.GetComponentsInChildren<TMPro.TextMeshPro>())
                {
                    Check(label.renderer.forceRenderingOff, "高さ数字がミニマップへ表示されます。");
                }

                Render(fullMap, "full-map-after-minimap.png", presentation);
                Check(lineMaterial.GetFloat("_MinimumOutlinePixels") == 0.0f,
                    "ミニマップの最小輪郭線幅が全体マップへ適用されています。");
                Check(groundMaterial.GetFloat("_ShowGrid") == 1.0f && roofMaterial.GetFloat("_ShowGrid") == 0.0f,
                    "全体マップへ戻った際にヘックス表示が復元されません。");
                foreach (HexCell cell in cells.Values)
                {
                    Check(!cell.GetComponent<Renderer>().forceRenderingOff, "全体マップの地面が復元されません。");
                }
                foreach (TMPro.TextMeshPro label in presentation.GetComponentsInChildren<TMPro.TextMeshPro>())
                {
                    Check(!label.renderer.forceRenderingOff, "ミニマップの後で全体マップの高さ数字が失われます。");
                }

                ValidateHeightOverRoute(scene, fullMap, presentation);

            }
            finally
            {
                presentation.Clear();
            }

            foreach (KeyValuePair<Renderer, bool> entry in previousStates)
            {
                Check(entry.Key.enabled == entry.Value, "盤面再生成時に元建物の描画状態が復元されません。");
            }
        }

        /// <summary>
        /// 共用マップと同じ座標系で建物と高さを抽出します。
        /// </summary>
        private static IReadOnlyList<MacroBuildingFootprint> GetMapBuildings(
            IReadOnlyDictionary<Vector2Int, HexCell> cells, Transform source)
        {
            var geometry = new MacroMapGeometry(Resources.Load<MacroMapStyle>("Rendering/Board/MacroMapStyle"));
            geometry.Build(cells, source, Vector3.zero);
            try
            {
                return geometry.Buildings;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(geometry.RoofMesh);
                UnityEngine.Object.DestroyImmediate(geometry.LineMesh);
            }
        }

        /// <summary>
        /// 数字を横切る経路色の帯を実際の経路Shaderで描画し、前後関係の確認画像を保存します。
        /// </summary>
        private static void ValidateHeightOverRoute(Scene scene, Camera camera, MacroBoardPresentation presentation)
        {
            TMPro.TextMeshPro label = presentation.GetComponentInChildren<TMPro.TextMeshPro>();
            Vector3 center = label.transform.TransformPoint(label.textBounds.center);
            var owner = new GameObject("Height Route Overlap", typeof(MeshFilter), typeof(MeshRenderer));
            SceneManager.MoveGameObjectToScene(owner, scene);
            owner.layer = 6;
            owner.transform.position = new Vector3(center.x, 10, center.z);
            var mesh = new Mesh
            {
                vertices = new[] { new Vector3(-35, 0, -2), new Vector3(-35, 0, 2),
                    new Vector3(35, 0, 2), new Vector3(35, 0, -2) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                colors = new[] { Color.magenta, Color.magenta, Color.magenta, Color.magenta }
            };
            try
            {
                owner.GetComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = owner.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = Resources.Load<Material>("UI/MovementPath");
                renderer.sortingOrder = 1;
                camera.transform.position = center + Vector3.up * 700.0f;
                camera.orthographicSize = 40.0f;
                Render(camera, "height-over-route.png", presentation, 800, 800);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>
        /// 実際の投影元から個別の建物を取得し、検証用メッシュを直ちに解放します。
        /// </summary>
        private static IReadOnlyList<MacroBuildingFootprint> GetBuildings(
            IReadOnlyDictionary<Vector2Int, HexCell> cells, Transform source)
        {
            var geometry = new MacroMapGeometry(Resources.Load<MacroMapStyle>("Rendering/Board/MacroMapStyle"));
            geometry.Build(cells, source, Vector3.left * 6000.0f);
            try
            {
                return geometry.Buildings;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(geometry.RoofMesh);
                UnityEngine.Object.DestroyImmediate(geometry.LineMesh);
            }
        }

        /// <summary>
        /// 各建物に必ず1つの正しい高さ数字があり、屋根中央に配置されることを検証します。
        /// </summary>
        private static void ValidateBuildingLabels(MacroBoardPresentation presentation,
            IReadOnlyList<MacroBuildingFootprint> buildings)
        {
            TMPro.TextMeshPro[] labels = presentation.GetComponentsInChildren<TMPro.TextMeshPro>(true);
            Check(labels.Length == buildings.Count, "建物ごとの高さ表示が不足しています。");
            for (int index = 0; index < buildings.Count; index++)
            {
                MacroBuildingFootprint building = buildings[index];
                TMPro.TextMeshPro label = labels[index];
                Check(label.text == building.Floor.ToString(), "建物の高さ数字が不正です。");
                Check(building.Contains(building.Center), "建物中央が屋根の外です。");
                Vector3 expected = new Vector3(building.Center.x, 0.15f, building.Center.z);
                label.ForceMeshUpdate(true);
                Check(Vector3.Distance(label.transform.TransformPoint(label.textBounds.center), expected) < 0.001f,
                    "数字の字形が中央からずれています。");
            }
        }

        /// <summary>
        /// 隣接する異なる高さ、離れた同じ高さと地面の除外を検証します。
        /// </summary>
        private static void ValidateRegionCases(Scene scene)
        {
            var cells = new Dictionary<Vector2Int, HexCell>();
            Vector2Int[] coordinates = { new(1, 1), new(1, 3), new(2, 2), new(9, 9), new(2, 4) };
            int[] floors = { 2, 2, 3, 2, 0 };
            for (int index = 0; index < coordinates.Length; index++)
            {
                var cellObject = new GameObject("Region Test");
                SceneManager.MoveGameObjectToScene(cellObject, scene);
                HexCell cell = cellObject.AddComponent<HexCell>();
                cell.SetFloor(floors[index]);
                cell.transform.position = new Vector3(coordinates[index].x, 0, coordinates[index].y);
                cells.Add(coordinates[index], cell);
            }

            IReadOnlyList<IReadOnlyList<Vector2Int>> regions = MacroRoofRegions.Find(cells);
            Check(regions.Count == 3 && regions[0].Count == 2, "隣接、高さ差または分離判定が不正です。");
            MacroBuildingFootprint first = CreateFootprint("First Building", new[]
            {
                new Vector3(0.5f, 0, 0.5f), new Vector3(1.5f, 0, 0.5f),
                new Vector3(1.5f, 0, 2.0f), new Vector3(0.5f, 0, 2.0f)
            }, new[] { 0, 1, 2, 0, 2, 3 }, cells);
            MacroBuildingFootprint second = CreateFootprint("Second Building", new[]
            {
                new Vector3(0.5f, 0, 2.0f), new Vector3(1.5f, 0, 2.0f),
                new Vector3(1.5f, 0, 3.5f), new Vector3(0.5f, 0, 3.5f)
            }, new[] { 0, 1, 2, 0, 2, 3 }, cells);
            Check(first.Floor == 2 && second.Floor == 2 &&
                Vector3.Distance(first.Center, new Vector3(1, 0, 1.25f)) < 0.001f &&
                Vector3.Distance(second.Center, new Vector3(1, 0, 2.75f)) < 0.001f,
                "隣接する同じ高さの建物の中央表示が不正です。");
            MacroBuildingFootprint concave = CreateFootprint("L Building", new[]
            {
                new Vector3(0, 0, 0), new Vector3(6, 0, 0), new Vector3(6, 0, 2),
                new Vector3(2, 0, 2), new Vector3(2, 0, 6), new Vector3(0, 0, 6)
            }, new[] { 0, 1, 2, 0, 2, 3, 0, 3, 5, 3, 4, 5 }, cells);
            Check(concave.Contains(concave.Center) && concave.Contains(concave.Center + Vector3.right * 0.5f) &&
                concave.Contains(concave.Center - Vector3.right * 0.5f) &&
                concave.Contains(concave.Center + Vector3.forward * 0.5f) &&
                concave.Contains(concave.Center - Vector3.forward * 0.5f),
                "L字型の数字位置が屋根の外または端です。");
            foreach (HexCell cell in cells.Values)
            {
                UnityEngine.Object.DestroyImmediate(cell.gameObject);
            }
        }

        /// <summary>
        /// 検証用の輪郭と三角形から建物情報を構築します。
        /// </summary>
        private static MacroBuildingFootprint CreateFootprint(string name, Vector3[] vertices,
            int[] indices, IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            var triangles = new List<Vector3>();
            var boundary = new List<(Vector3, Vector3)>();
            foreach (int index in indices)
            {
                triangles.Add(vertices[index]);
            }

            for (int index = 0; index < vertices.Length; index++)
            {
                boundary.Add((vertices[index], vertices[(index + 1) % vertices.Length]));
            }

            return new MacroBuildingFootprint(name, triangles, boundary, cells);
        }

        /// <summary>
        /// 実際のボード生成と同じ座標間隔でセルを配置します。
        /// </summary>
        private static Dictionary<Vector2Int, HexCell> CreateCells(Scene scene, BoardData data)
        {
            var rows = JsonConvert.DeserializeObject<Dictionary<string, List<int>>>(data.BoardJson.text);
            var cells = new Dictionary<Vector2Int, HexCell>();
            for (int row = 0; row < rows.Count; row++)
            {
                List<int> floors = rows[(row + 1).ToString()];
                for (int column = 0; column < floors.Count; column++)
                {
                    int floor = floors[column];
                    if (floor < 0)
                    {
                        continue;
                    }

                    GameObject cellObject = UnityEngine.Object.Instantiate(data.SpaceLevelZeroPrefab);
                    SceneManager.MoveGameObjectToScene(cellObject, scene);
                    cellObject.layer = 6;
                    cellObject.transform.position = new Vector3(-3000.0f - column * data.Scale * 0.95f,
                        0.0f, -row * data.Scale * Mathf.Sin(60.0f) * 1.8f);
                    cellObject.transform.rotation = Quaternion.Euler(0, 90, 0);
                    cellObject.transform.localScale = new Vector3(data.Scale, 0.001f, data.Scale);
                    HexCell cell = cellObject.GetComponent<HexCell>();
                    cell.SetFloor(floor);
                    cell.SetCoordinate(column + 1, row + 1);
                    cells.Add(cell.GetCoordinate(), cell);
                }
            }

            return cells;
        }

        /// <summary>
        /// マクロレイヤーだけを描画する独立カメラを生成します。
        /// </summary>
        private static Camera CreateCamera(Scene scene, IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            var cameraObject = new GameObject("City Map Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.orthographic = true;
            camera.cullingMask = 1 << 6;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.15f, 0.16f);
            camera.farClipPlane = 2000.0f;
            camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            Bounds bounds = default;
            bool initialized = false;
            foreach (HexCell cell in cells.Values)
            {
                Bounds cellBounds = cell.GetComponent<MeshRenderer>().bounds;
                if (!initialized)
                {
                    bounds = cellBounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(cellBounds);
                }
            }

            camera.transform.position = bounds.center + Vector3.up * 700.0f;
            camera.orthographicSize = Mathf.Max(bounds.extents.z, bounds.extents.x / 0.9f) * 1.05f;
            return camera;
        }

        /// <summary>
        /// 実際のShaderで描画して検証画像を保存します。
        /// </summary>
        private static void Render(Camera camera, string name, MacroBoardPresentation presentation,
            int width = 1440, int height = 1600, float zoomOut = 1.0f)
        {
            var target = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                presentation.UpdateHeightLabelScale(camera, zoomOut);
                ValidateLabelPixelHeight(camera, presentation, zoomOut);
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(k_OutputDirectory, name), texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        /// <summary>
        /// 実際の字形を画面へ投影し、ズーム値と描画解像度に応じた高さになることを検証します。
        /// </summary>
        private static void ValidateLabelPixelHeight(Camera camera, MacroBoardPresentation presentation, float zoomOut)
        {
            if (!presentation.AreHeightsVisible)
            {
                return;
            }

            float expected = Resources.Load<MacroMapStyle>("Rendering/Board/MacroMapStyle").GetHeightPixelSize(zoomOut);
            expected *= camera.pixelHeight / 1080.0f;
            foreach (TMPro.TextMeshPro label in presentation.GetComponentsInChildren<TMPro.TextMeshPro>())
            {
                label.ForceMeshUpdate();
                Bounds bounds = label.textBounds;
                Vector3 bottom = label.transform.TransformPoint(bounds.center - Vector3.up * bounds.extents.y);
                Vector3 top = label.transform.TransformPoint(bounds.center + Vector3.up * bounds.extents.y);
                Vector3 first = camera.WorldToScreenPoint(bottom);
                Vector3 second = camera.WorldToScreenPoint(top);
                float height = Vector2.Distance(new Vector2(first.x, first.y), new Vector2(second.x, second.y));
                Check(Mathf.Abs(height - expected) < 0.1f,
                    $"高さ数字の画面サイズが変動しています: {height} / {expected}");
            }
        }

        /// <summary>
        /// 領域内の座標を列挙して確認します。
        /// </summary>
        private static bool ContainsCoordinate(this IReadOnlyList<Vector2Int> region, Vector2Int coordinate)
        {
            foreach (Vector2Int candidate in region)
            {
                if (candidate == coordinate)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 不正な状態を検証失敗として報告します。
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
