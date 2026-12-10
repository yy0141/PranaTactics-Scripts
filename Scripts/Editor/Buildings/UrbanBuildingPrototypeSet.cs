using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 4種類の試作定義、Prefab、縮尺確認用プレビューを生成します。
    /// </summary>
    internal static class UrbanBuildingPrototypeSet
    {
        /// <summary>
        /// 試作セットを実戦マップから採寸して作成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Generate Four Prototypes")]
        internal static void Generate()
        {
            if (EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("再生を停止して生成してください。");
            }
            Bounds reference = UrbanBuildingReference.Measure(out float cellSize, out string report);
            float width = reference.size.x / cellSize;
            float depth = reference.size.z / cellSize;
            float levelHeight = Mathf.Max(width, depth) * 0.35f;
            report += $"試作寸法: 平面は1マス={cellSize:F5} world units。高さは車1台の外形と屋根の余裕から別設定。\n";
            report += $"基準の長辺={Mathf.Max(reference.size.x, reference.size.z):F3}、カーポート高さ=長辺×0.35={levelHeight * cellSize:F3}。\n";
            string definitions = "Assets/Art/Buildings/Definitions";
            Directory.CreateDirectory(definitions);
            AssetDatabase.Refresh();
            var prefabs = new GameObject[4];
            for (int index = 0; index < prefabs.Length; index++)
            {
                UrbanBuildingKind kind = (UrbanBuildingKind)index;
                string path = $"{definitions}/{kind}.asset";
                UrbanBuildingDefinition definition = AssetDatabase.LoadAssetAtPath<UrbanBuildingDefinition>(path);
                if (definition == null)
                {
                    definition = ScriptableObject.CreateInstance<UrbanBuildingDefinition>();
                    definition.name = kind.ToString();
                    Vector2[] footprint = Rectangle(width * (index == 2 ? 1 : index == 1 ? 2.5f : 2),
                        depth * (index == 2 ? 1 : 1.3f));
                    if (kind == UrbanBuildingKind.Apartment)
                    {
                        float w = width * 1.5f;
                        float d = depth * 0.8f;
                        footprint = new[] { new Vector2(-w, -d), new Vector2(w, -d),
                            new Vector2(w, 0), new Vector2(0, 0), new Vector2(0, d), new Vector2(-w, d) };
                    }
                    Color wall = kind == UrbanBuildingKind.Warehouse ? new Color(0.48f, 0.63f, 0.68f) :
                        kind == UrbanBuildingKind.Apartment ? new Color(0.76f, 0.70f, 0.59f) : new Color(0.88f, 0.79f, 0.63f);
                    Color roof = kind == UrbanBuildingKind.House ? new Color(0.53f, 0.23f, 0.17f) :
                        kind == UrbanBuildingKind.Apartment ? new Color(0.52f, 0.55f, 0.55f) : new Color(0.26f, 0.36f, 0.41f);
                    float storyHeight = levelHeight * (kind == UrbanBuildingKind.House ? 1.35f :
                        kind == UrbanBuildingKind.Apartment ? 1.25f : kind == UrbanBuildingKind.Warehouse ? 1.15f : 1);
                    int levels = kind == UrbanBuildingKind.House ? 2 : kind == UrbanBuildingKind.Apartment ? 3 : 1;
                    float baseRise = Mathf.Min(width * 0.18f, levelHeight * 0.15f);
                    float roofRise = kind == UrbanBuildingKind.House ? 0.28f :
                        kind == UrbanBuildingKind.Warehouse ? 0.32f : kind == UrbanBuildingKind.Apartment ? 0 : baseRise;
                    if (kind == UrbanBuildingKind.House || kind == UrbanBuildingKind.Warehouse)
                    {
                        storyHeight += (roofRise - baseRise) / levels;
                    }
                    definition.Initialize(kind, footprint, cellSize, storyHeight, levels, roofRise, wall, roof);
                    AssetDatabase.CreateAsset(definition, path);
                }
                prefabs[index] = UrbanBuildingGenerator.Generate(definition);
                report += $"{kind}: Roof height={definition.Height * definition.CellSize:F3}, " +
                    $"Overhang={definition.RoofOverhang * definition.CellSize:F3}, " +
                    $"Levels={definition.Levels}, {AssetDatabase.GetAssetPath(prefabs[index])}\n";
            }
            float unitHeight = levelHeight * cellSize * 0.85f;
            report += $"比較用3頭身モデルの高さ={unitHeight:F3} world units ({unitHeight / cellSize:F3}マス)。実Unitへの適用は行いません。\n";
            GenerateGallery(prefabs, cellSize, unitHeight, out string galleryReport);
            report += galleryReport;
            Directory.CreateDirectory("Documentation/Previews");
            File.WriteAllText("Documentation/UrbanBuildingGeneration.txt", report);
            AssetDatabase.Refresh();
            Selection.activeObject = prefabs[2];
            Debug.Log("[Urban Buildings] 試作4種類の生成完了\n" + report);
        }

        /// <summary>
        /// 中心を原点とする長方形を作成します。
        /// </summary>
        private static Vector2[] Rectangle(float width, float depth)
        {
            return new[] { new Vector2(-width / 2, -depth / 2), new Vector2(width / 2, -depth / 2),
                new Vector2(width / 2, depth / 2), new Vector2(-width / 2, depth / 2) };
        }

        /// <summary>
        /// 地形の衝突判定を実際のPhysicsSceneで検証し、一覧を撮影します。
        /// </summary>
        private static void GenerateGallery(GameObject[] prefabs, float cellSize, float unitHeight, out string report)
        {
            var preview = new PreviewRenderUtility();
            var gallery = new GameObject("UrbanBuildingGallery");
            Texture2D image = null;
            try
            {
                preview.AddSingleGO(gallery);
                float spacing = cellSize * 6;
                Vector3[] positions = { new Vector3(-spacing / 2, 0, -spacing / 2),
                    new Vector3(-spacing / 2, 0, spacing / 2), new Vector3(spacing / 2, 0, -spacing / 2),
                    new Vector3(spacing / 2, 0, spacing / 2) };
                for (int index = 0; index < prefabs.Length; index++)
                {
                    GameObject instance = PrefabUtility.InstantiatePrefab(prefabs[index], gallery.scene) as GameObject;
                    instance.transform.SetParent(gallery.transform, false);
                    instance.transform.localPosition = positions[index];
                    Validate(instance);
                    UrbanBuildingDefinition definition = AssetDatabase.LoadAssetAtPath<UrbanBuildingDefinition>(
                        $"Assets/Art/Buildings/Definitions/{(UrbanBuildingKind)index}.asset");
                    ValidateOverhang(instance, definition);
                    AddScaleFigure(gallery.transform, positions[index] + new Vector3(-cellSize * 1.5f, 0, -cellSize * 1.8f), unitHeight);
                    Mesh roofMesh = instance.transform.Find("Visuals/Roof").GetComponent<MeshFilter>().sharedMesh;
                    int[] roofTriangles = roofMesh.triangles;
                    Vector3[] roofVertices = roofMesh.vertices;
                    float largestArea = 0;
                    Vector3 standingPoint = default;
                    for (int triangle = 0; triangle < roofTriangles.Length; triangle += 3)
                    {
                        Vector3 a = roofVertices[roofTriangles[triangle]];
                        Vector3 b = roofVertices[roofTriangles[triangle + 1]];
                        Vector3 c = roofVertices[roofTriangles[triangle + 2]];
                        float area = Vector3.Cross(b - a, c - a).y;
                        if (area > largestArea)
                        {
                            largestArea = area;
                            standingPoint = instance.transform.TransformPoint((a + b + c) / 3);
                        }
                    }
                    standingPoint = ValidateRooftopSpace(instance, definition, standingPoint);
                    AddScaleFigure(gallery.transform, standingPoint, unitHeight);
                    Primitive(gallery.transform, "Sidewalk", PrimitiveType.Cube,
                        positions[index] + Vector3.down * cellSize * 0.035f,
                        new Vector3(cellSize * 5.4f, cellSize * 0.06f, cellSize * 5.4f),
                        new Color(0.53f, 0.56f, 0.55f));
                }
                Primitive(gallery.transform, "Road", PrimitiveType.Cube, Vector3.down * cellSize * 0.1f,
                    new Vector3(cellSize * 12.5f, cellSize * 0.08f, cellSize * 12.5f), new Color(0.19f, 0.23f, 0.25f));
                for (int lane = -5; lane <= 5; lane++)
                {
                    Primitive(gallery.transform, "Road marking", PrimitiveType.Cube,
                        new Vector3(lane * cellSize, -cellSize * 0.055f, 0),
                        new Vector3(cellSize * 0.5f, 0.01f, cellSize * 0.035f), new Color(0.84f, 0.81f, 0.64f));
                }
                string folder = UrbanBuildingGenerator.k_Output;
                PrefabUtility.SaveAsPrefabAsset(gallery, $"{folder}/UrbanBuildingGallery.prefab");
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.11f, 0.16f, 0.20f);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = cellSize * 8.1f;
                preview.camera.nearClipPlane = 0.1f;
                preview.camera.farClipPlane = cellSize * 100;
                preview.camera.transform.position = new Vector3(cellSize * -14, cellSize * 15, cellSize * -21);
                preview.camera.transform.LookAt(new Vector3(0, cellSize * 1.5f, 0));
                preview.lights[0].intensity = 1.3f;
                preview.lights[0].transform.rotation = Quaternion.Euler(45, -35, 0);
                preview.lights[1].intensity = 0.7f;
                preview.ambientColor = new Color(0.55f, 0.6f, 0.68f);
                preview.BeginStaticPreview(new Rect(0, 0, 1600, 1200));
                preview.Render(true);
                image = preview.EndStaticPreview();
                Directory.CreateDirectory("Documentation/Previews");
                File.WriteAllBytes("Documentation/Previews/UrbanBuildings.png", image.EncodeToPNG());
                SaveScene(gallery, cellSize);
                report = "Physics: 4棟の屋根上Raycast・法線・MeshColliderの一致、軒先の着地判定を検証済み。\n" +
                    "Clearance: 外壁装飾と屋根下面の間隔は0.025マス以上。\n" +
                    "Gallery: Assets/Art/Buildings/Generated/UrbanBuildingGallery.prefab\n" +
                    "Scene: Assets/Scenes/UrbanBuildingPreview.unity\n" +
                    "Preview: Documentation/Previews/UrbanBuildings.png\n";
            }
            finally
            {
                preview.Cleanup();
                if (image != null)
                {
                    UnityEngine.Object.DestroyImmediate(image);
                }
            }
        }

        /// <summary>
        /// 展示用シーンを保存し、編集中のシーンへ戻します。
        /// </summary>
        private static void SaveScene(GameObject gallery, float cellSize)
        {
            const string scenePath = "Assets/Scenes/UrbanBuildingPreview.unity";
            Scene loaded = SceneManager.GetSceneByPath(scenePath);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                UpdateLoadedGallery(loaded, gallery, scenePath);
                return;
            }
            Scene original = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                GameObject instance = UnityEngine.Object.Instantiate(gallery);
                instance.name = "UrbanBuildingGallery";
                SceneManager.MoveGameObjectToScene(instance, scene);
                SceneManager.SetActiveScene(scene);
                var cameraObject = new GameObject("Preview Camera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.11f, 0.16f, 0.2f);
                camera.orthographic = true;
                camera.orthographicSize = cellSize * 7;
                camera.farClipPlane = cellSize * 100;
                camera.transform.position = new Vector3(-14, 15, -21) * cellSize;
                camera.transform.LookAt(Vector3.up * cellSize);
                var lightObject = new GameObject("Sun", typeof(Light));
                SceneManager.MoveGameObjectToScene(lightObject, scene);
                Light sun = lightObject.GetComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.4f;
                sun.transform.rotation = Quaternion.Euler(45, -35, 0);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                {
                    throw new InvalidOperationException("建物の比較シーンを保存できませんでした。");
                }
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// 開いている比較シーンの展示物を更新し、同じパスへの重複保存を避けます。
        /// </summary>
        private static void UpdateLoadedGallery(Scene scene, GameObject gallery, string scenePath)
        {
            if (scene.isDirty)
            {
                throw new InvalidOperationException("比較シーンに未保存の変更があります。保存後に再生成してください。");
            }
            GameObject previous = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "UrbanBuildingGallery")
                {
                    if (previous != null)
                    {
                        throw new InvalidOperationException("比較シーンに展示物が複数あります。");
                    }
                    previous = root;
                }
            }
            GameObject replacement = UnityEngine.Object.Instantiate(gallery);
            replacement.name = "UrbanBuildingGallery";
            SceneManager.MoveGameObjectToScene(replacement, scene);
            Undo.RegisterCreatedObjectUndo(replacement, "Update building gallery");
            if (previous != null)
            {
                Undo.DestroyObjectImmediate(previous);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, scenePath))
            {
                throw new InvalidOperationException("建物の比較シーンを保存できませんでした。");
            }
        }

        /// <summary>
        /// 屋根と外観が同じメッシュを持ち、上から着地できることを確認します。
        /// </summary>
        private static void Validate(GameObject building)
        {
            MeshFilter roof = building.transform.Find("Visuals/Roof").GetComponent<MeshFilter>();
            MeshCollider collider = building.transform.Find("Collision/Roof").GetComponent<MeshCollider>();
            if (collider.convex || collider.sharedMesh != roof.sharedMesh)
            {
                throw new InvalidOperationException("屋根の外観と衝突判定が一致しません。");
            }
            Physics.SyncTransforms();
            Vector3[] vertices = roof.sharedMesh.vertices;
            int[] triangles = roof.sharedMesh.triangles;
            int checkedCount = 0;
            for (int triangle = 0; triangle < triangles.Length; triangle += 3)
            {
                Vector3 a = building.transform.TransformPoint(vertices[triangles[triangle]]);
                Vector3 b = building.transform.TransformPoint(vertices[triangles[triangle + 1]]);
                Vector3 c = building.transform.TransformPoint(vertices[triangles[triangle + 2]]);
                if (Vector3.Cross(b - a, c - a).y <= 0.00001f)
                {
                    continue;
                }
                Vector3 center = (a + b + c) / 3;
                if (!collider.Raycast(new Ray(center + Vector3.up * 200, Vector3.down), out RaycastHit hit, 400) ||
                    hit.normal.y < 0.5f || Mathf.Abs(hit.point.y - center.y) > 0.02f)
                {
                    throw new InvalidOperationException($"{building.name}: 屋根の三角形{triangle / 3}への着地判定が不一致です。");
                }
                checkedCount++;
            }
            if (checkedCount == 0)
            {
                throw new InvalidOperationException($"{building.name}: 上向きの屋根面がありません。");
            }
        }

        /// <summary>
        /// 屋上設備の衝突形状と、比較用Unitの身体を置ける屋根面の割合を検証します。
        /// </summary>
        private static Vector3 ValidateRooftopSpace(GameObject building, UrbanBuildingDefinition definition, Vector3 preferred)
        {
            if (definition.Kind != UrbanBuildingKind.Apartment)
            {
                return preferred;
            }
            foreach (string name in new[] { "RoofStructures", "RoofDetails" })
            {
                MeshFilter visual = building.transform.Find("Visuals/" + name).GetComponent<MeshFilter>();
                MeshCollider collision = building.transform.Find("Collision/" + name).GetComponent<MeshCollider>();
                if (visual.sharedMesh != collision.sharedMesh || collision.convex)
                {
                    throw new InvalidOperationException("屋上設備の見た目と衝突判定が一致しません。");
                }
            }
            MeshCollider roof = building.transform.Find("Collision/Roof").GetComponent<MeshCollider>();
            Physics.SyncTransforms();
            PhysicsScene physics = building.scene.GetPhysicsScene();
            var overlaps = new Collider[16];
            Bounds bounds = roof.sharedMesh.bounds;
            float cellSize = definition.CellSize;
            int roofPoints = 0;
            int clearPoints = 0;
            float closestDistance = float.PositiveInfinity;
            Vector3 standing = preferred;
            for (int x = 0; x < 20; x++)
            {
                for (int z = 0; z < 20; z++)
                {
                    Vector3 origin = building.transform.TransformPoint(new Vector3(
                        Mathf.Lerp(bounds.min.x, bounds.max.x, (x + 0.5f) / 20), definition.Height + 1,
                        Mathf.Lerp(bounds.min.z, bounds.max.z, (z + 0.5f) / 20)));
                    if (!roof.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, cellSize * 2))
                    {
                        continue;
                    }
                    roofPoints++;
                    Vector3 feet = hit.point + Vector3.up * (cellSize * 0.015f);
                    int count = physics.OverlapCapsule(feet + Vector3.up * (cellSize * 0.10f),
                        feet + Vector3.up * (cellSize * 0.50f), cellSize * 0.10f,
                        overlaps, LayerMask.GetMask("Wall"), QueryTriggerInteraction.Ignore);
                    if (count > 0)
                    {
                        continue;
                    }
                    clearPoints++;
                    float distance = (hit.point - preferred).sqrMagnitude;
                    if (distance < closestDistance)
                    {
                        closestDistance = distance;
                        standing = hit.point;
                    }
                }
            }
            float clearRatio = roofPoints == 0 ? 0 : (float)clearPoints / roofPoints;
            if (clearRatio < 0.55f)
            {
                throw new InvalidOperationException($"アパート屋上の空き面積が不足しています。身体空間の確認点={clearPoints}/{roofPoints}");
            }
            Debug.Log($"[Urban roof physics] 半径0.1マス・高さ0.6マスの身体空間を置ける点={clearPoints}/{roofPoints} ({clearRatio:P0})");
            return standing;
        }

        /// <summary>
        /// 張り出した各辺で着地でき、L字の欠けた領域を屋根が塞いでいないことを確認します。
        /// </summary>
        private static void ValidateOverhang(GameObject building, UrbanBuildingDefinition definition)
        {
            if (definition.RoofOverhang == 0)
            {
                return;
            }
            MeshCollider roof = building.transform.Find("Collision/Roof").GetComponent<MeshCollider>();
            Vector2[] polygon = UrbanBuildingMesh.Normalize(definition.Footprint);
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                Vector2 tangent = (b - a).normalized;
                Vector2 sample = (a + b) * 0.5f + new Vector2(tangent.y, -tangent.x) * definition.RoofOverhang * 0.5f;
                Vector3 origin = building.transform.TransformPoint(new Vector3(sample.x, definition.Height + 1, sample.y));
                if (!roof.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit,
                    definition.CellSize * (definition.Height + 2)) || hit.normal.y < 0.5f)
                {
                    throw new InvalidOperationException($"{building.name}: 辺{edge}の軒先に着地できません。");
                }
            }
            Vector2[] outline = UrbanBuildingMesh.ExpandFootprint(polygon, definition.RoofOverhang);
            Vector2 minimum = outline[0];
            Vector2 maximum = outline[0];
            foreach (Vector2 point in outline)
            {
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
            for (int x = 0; x < 16; x++)
            {
                for (int z = 0; z < 16; z++)
                {
                    Vector2 point = new Vector2(Mathf.Lerp(minimum.x, maximum.x, (x + 0.5f) / 16),
                        Mathf.Lerp(minimum.y, maximum.y, (z + 0.5f) / 16));
                    bool inside = false;
                    float closestEdge = float.PositiveInfinity;
                    for (int edge = 0; edge < outline.Length; edge++)
                    {
                        Vector2 a = outline[edge];
                        Vector2 b = outline[(edge + 1) % outline.Length];
                        float fraction = Mathf.Clamp01(Vector2.Dot(point - a, b - a) / (b - a).sqrMagnitude);
                        closestEdge = Mathf.Min(closestEdge, Vector2.Distance(point, Vector2.Lerp(a, b, fraction)));
                        if ((a.y > point.y) != (b.y > point.y) &&
                            point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                        {
                            inside = !inside;
                        }
                    }
                    if (closestEdge < 0.001f)
                    {
                        continue;
                    }
                    Vector3 origin = building.transform.TransformPoint(new Vector3(point.x,
                        definition.Height + 1, point.y));
                    bool hit = roof.Raycast(new Ray(origin, Vector3.down), out _,
                        definition.CellSize * (definition.Height + 2));
                    if (hit != inside)
                    {
                        throw new InvalidOperationException($"{building.name}: 屋根の輪郭と着地判定が一致しません。位置={point}");
                    }
                }
            }
        }

        /// <summary>
        /// 実Unitを変更せず、3頭身の大きさを比較するモデルを配置します。
        /// </summary>
        private static void AddScaleFigure(Transform parent, Vector3 position, float height)
        {
            Color suit = new Color(0.22f, 0.56f, 0.55f);
            Primitive(parent, "Scale figure head", PrimitiveType.Sphere, position + Vector3.up * height * 5 / 6,
                Vector3.one * height / 3, new Color(0.94f, 0.76f, 0.57f));
            Primitive(parent, "Scale figure body", PrimitiveType.Cube, position + Vector3.up * height * 0.5f,
                new Vector3(height * 0.32f, height / 3, height * 0.21f), suit);
            foreach (float side in new[] { -1.0f, 1.0f })
            {
                Primitive(parent, "Scale figure leg", PrimitiveType.Cube,
                    position + new Vector3(height * side * 0.09f, height / 6, 0),
                    new Vector3(height * 0.13f, height / 3, height * 0.16f), new Color(0.14f, 0.22f, 0.28f));
            }
        }

        /// <summary>
        /// 比較用展示物を生成します。
        /// </summary>
        private static void Primitive(Transform parent, string name, PrimitiveType kind, Vector3 position, Vector3 size, Color color)
        {
            GameObject shape = GameObject.CreatePrimitive(kind);
            shape.name = name;
            SceneManager.MoveGameObjectToScene(shape, parent.gameObject.scene);
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = size;
            UnityEngine.Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.GetComponent<MeshRenderer>().sharedMaterial = UrbanBuildingGenerator.Material(color, "Plain");
        }
    }
}
