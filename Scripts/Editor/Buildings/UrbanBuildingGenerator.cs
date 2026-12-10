using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 保存済み定義から外観メッシュと独立した地形Colliderを焼き込みます。
    /// </summary>
    internal static class UrbanBuildingGenerator
    {
        /// <summary>
        /// 生成物の保存先です。
        /// </summary>
        internal const string k_Output = "Assets/Art/Buildings/Generated";

        /// <summary>
        /// 屋根の厚さです。マス単位で指定します。
        /// </summary>
        private const float k_RoofThickness = 0.07f;

        /// <summary>
        /// 軒下と外壁の装飾の間に確保する距離です。
        /// </summary>
        private const float k_RoofDecorationClearance = 0.025f;

        /// <summary>
        /// 1棟を生成し、定義ごとのPrefabとして保存します。
        /// </summary>
        internal static GameObject Generate(UrbanBuildingDefinition definition)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }
            Vector2[] polygon = UrbanBuildingMesh.Normalize(definition.Footprint);
            UrbanBuildingMesh.Triangulate(polygon);
            if (!float.IsFinite(definition.CellSize) || !float.IsFinite(definition.Height) ||
                !float.IsFinite(definition.RoofRise) || definition.CellSize < 0.1f ||
                !float.IsFinite(definition.RoofOverhang) || definition.RoofOverhang < 0 ||
                definition.Levels < 1 || definition.Levels > 5 || definition.RoofRise < 0 ||
                definition.Height - definition.RoofRise < 0.25f)
            {
                throw new ArgumentException("高さ・縮尺・段数・屋根の高低差を確認してください。");
            }
            string folder = $"{k_Output}/{definition.name}";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            Scene scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject(definition.name);
            SceneManager.MoveGameObjectToScene(root, scene);
            var walls = new UrbanBuildingMesh();
            var roof = new UrbanBuildingMesh();
            var frame = new UrbanBuildingMesh();
            var glass = new UrbanBuildingMesh();
            var metal = new UrbanBuildingMesh();
            var car = new UrbanBuildingMesh();
            var joinery = new UrbanBuildingMesh();
            var roofStructure = new UrbanBuildingMesh();
            var roofDetail = new UrbanBuildingMesh();
            try
            {
                float minX = float.PositiveInfinity;
                float maxX = float.NegativeInfinity;
                float minZ = float.PositiveInfinity;
                float maxZ = float.NegativeInfinity;
                foreach (Vector2 point in polygon)
                {
                    minX = Mathf.Min(minX, point.x);
                    maxX = Mathf.Max(maxX, point.x);
                    minZ = Mathf.Min(minZ, point.y);
                    maxZ = Mathf.Max(maxZ, point.y);
                }
                bool carport = definition.Kind == UrbanBuildingKind.Carport;
                float rise = definition.Kind == UrbanBuildingKind.Apartment ? 0 : definition.RoofRise;
                float height = definition.Height;
                float eave = height - rise;
                float middle = (minX + maxX) * 0.5f;
                float halfWidth = (maxX - minX) * 0.5f;
                Func<float, float> roofTop = x => height - rise *
                    (carport ? Mathf.Pow((x - middle) / halfWidth, 2) : Mathf.Abs((x - middle) / halfWidth));
                Vector2[] roofPolygon = UrbanBuildingMesh.ExpandFootprint(polygon, definition.RoofOverhang);
                float roofExtent = halfWidth;
                float lowestRoofBottom = float.PositiveInfinity;
                foreach (Vector2 point in roofPolygon)
                {
                    roofExtent = Mathf.Max(roofExtent, Mathf.Abs(point.x - middle));
                    lowestRoofBottom = Mathf.Min(lowestRoofBottom, roofTop(point.x) - k_RoofThickness);
                }
                float decorationCeiling = lowestRoofBottom - k_RoofDecorationClearance;
                if (!carport && decorationCeiling < 0.2f)
                {
                    throw new ArgumentException("軒下が低すぎます。屋根の張り出しを減らすか建物の高さを増やしてください。");
                }
                int slices = carport ? 20 : 2;
                if (carport)
                {
                    BuildCarport(polygon, frame, car, glass, metal, minX, maxX, minZ, maxZ, eave);
                }
                else
                {
                    walls.Extrude(polygon, x => roofTop(x) - k_RoofThickness, x => 0, minX, maxX, 2);
                    if (definition.Kind == UrbanBuildingKind.House || definition.Kind == UrbanBuildingKind.Apartment)
                    {
                        string facadeReport = UrbanResidentialFacade.Build(definition, polygon,
                            frame, glass, metal, joinery, eave, decorationCeiling);
                        Debug.Log("[Urban facade] " + facadeReport);
                    }
                    else
                    {
                        BuildWarehouseFacade(definition, polygon, frame, glass, metal, eave, decorationCeiling);
                    }
                    ValidateDecorationClearance(frame, glass, metal, joinery, lowestRoofBottom);
                    if (definition.Kind == UrbanBuildingKind.Apartment)
                    {
                        Debug.Log("[Urban rooftop] " + UrbanApartmentRoof.Build(definition, polygon, roofStructure, roofDetail));
                    }
                }
                roof.Extrude(roofPolygon, roofTop, x => roofTop(x) - k_RoofThickness,
                    middle - roofExtent, middle + roofExtent, slices);
                Transform visuals = new GameObject("Visuals").transform;
                visuals.SetParent(root.transform, false);
                Transform collision = new GameObject("Collision").transform;
                collision.SetParent(root.transform, false);
                AddMesh(walls, "Walls", definition.WallColor, "Stucco", folder, visuals, collision, !carport);
                string roofSurface = definition.Kind == UrbanBuildingKind.Apartment ? "Membrane" : carport ? "Metal" : "Roof";
                AddMesh(roof, "Roof", definition.RoofColor, roofSurface, folder, visuals, collision, true);
                AddMesh(frame, "Trim", new Color(0.81f, 0.85f, 0.82f), "Plain", folder, visuals, collision, carport);
                AddMesh(glass, "Glass", new Color(0.12f, 0.30f, 0.39f), "Glass", folder, visuals, collision, false);
                AddMesh(metal, "Details", new Color(0.22f, 0.29f, 0.32f), "Metal", folder, visuals, collision, false);
                AddMesh(car, "Car", new Color(0.67f, 0.29f, 0.20f), "Plain", folder, visuals, collision, false);
                AddMesh(joinery, "Joinery", new Color(0.37f, 0.25f, 0.17f), "Wood", folder, visuals, collision, false);
                AddMesh(roofStructure, "RoofStructures", definition.WallColor, "Stucco", folder, visuals, collision, true);
                AddMesh(roofDetail, "RoofDetails", new Color(0.33f, 0.38f, 0.40f), "Plain", folder, visuals, collision, true);
                root.transform.localScale = Vector3.one * definition.CellSize;
                string path = $"{folder}/{definition.name}.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 倉庫の外壁に窓、階の帯、シャッターを配置します。
        /// </summary>
        private static void BuildWarehouseFacade(UrbanBuildingDefinition definition, Vector2[] polygon,
            UrbanBuildingMesh trim, UrbanBuildingMesh glass, UrbanBuildingMesh detail, float eave, float decorationCeiling)
        {
            float floorHeight = eave / definition.Levels;
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 start = polygon[edge];
                Vector2 end = polygon[(edge + 1) % polygon.Length];
                Vector2 tangent = (end - start).normalized;
                float length = Vector2.Distance(start, end);
                Vector3 center = new Vector3((start.x + end.x) * 0.5f, 0, (start.y + end.y) * 0.5f);
                Vector3 normal = new Vector3(tangent.y, 0, -tangent.x);
                Quaternion rotation = Quaternion.LookRotation(normal);
                int bandCount = definition.Levels + (definition.Kind == UrbanBuildingKind.Apartment ? 1 : 0);
                for (int level = 0; level < bandCount; level++)
                {
                    float bandCenter = Mathf.Min(level * floorHeight + 0.035f, decorationCeiling - 0.035f);
                    trim.Box(center + Vector3.up * bandCenter,
                        new Vector3(length, 0.07f, 0.08f), rotation);
                }
                int count = Mathf.Max(1, Mathf.FloorToInt(length / 0.8f));
                if (definition.Kind == UrbanBuildingKind.Warehouse && edge == 0)
                {
                    count = 1;
                }
                for (int level = 0; level < definition.Levels; level++)
                {
                    for (int slot = 0; slot < count; slot++)
                    {
                        Vector2 point = Vector2.Lerp(start, end, (slot + 0.5f) / count);
                        Vector3 position = new Vector3(point.x, level * floorHeight + floorHeight * 0.56f, point.y);
                        float width = Mathf.Min(length / count * 0.63f, 0.65f);
                        float windowHeight = Mathf.Min(floorHeight * 0.5f, 0.8f);
                        bool entrance = edge == 0 && level == 0 && slot == count / 2;
                        if (entrance)
                        {
                            width = Mathf.Min(length * 0.65f, definition.Kind == UrbanBuildingKind.Warehouse ? 1.8f : 0.55f);
                            windowHeight = floorHeight * 0.78f;
                            windowHeight = Mathf.Min(windowHeight, decorationCeiling - 0.05f);
                            position.y = windowHeight * 0.5f;
                        }
                        position.y = Mathf.Min(position.y, decorationCeiling - windowHeight * 0.5f - 0.05f);
                        trim.Box(position + normal * 0.035f, new Vector3(width + 0.1f, windowHeight + 0.1f, 0.08f), rotation);
                        UrbanBuildingMesh pane = entrance ? detail : glass;
                        pane.Box(position + normal * 0.085f, new Vector3(width, windowHeight, 0.025f), rotation);
                        if (entrance && definition.Kind == UrbanBuildingKind.Warehouse)
                        {
                            for (float y = 0.1f; y < windowHeight; y += 0.12f)
                            {
                                trim.Box(new Vector3(point.x, y, point.y) + normal * 0.105f,
                                    new Vector3(width, 0.018f, 0.015f), rotation);
                            }
                            break;
                        }
                        if (!entrance)
                        {
                            trim.Box(position + normal * 0.105f, new Vector3(0.035f, windowHeight, 0.03f), rotation);
                            trim.Box(position + normal * 0.105f, new Vector3(width, 0.03f, 0.03f), rotation);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 外壁の装飾全体が軒下より低く、屋根と交差しないことを確認します。
        /// </summary>
        private static void ValidateDecorationClearance(UrbanBuildingMesh trim, UrbanBuildingMesh glass,
            UrbanBuildingMesh detail, UrbanBuildingMesh joinery, float lowestRoofBottom)
        {
            foreach (UrbanBuildingMesh builder in new[] { trim, glass, detail, joinery })
            {
                Mesh mesh = builder.Create("Roof clearance validation");
                try
                {
                    if (mesh.vertexCount > 0 && mesh.bounds.max.y >
                        lowestRoofBottom - k_RoofDecorationClearance + 0.0001f)
                    {
                        throw new InvalidOperationException("軒下と外壁の装飾が近すぎます。階高を増やすか張り出しを減らしてください。");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }
        }

        /// <summary>
        /// 開放式の柱と、輪郭の内側に収まる車1台を構築します。
        /// </summary>
        private static void BuildCarport(Vector2[] polygon, UrbanBuildingMesh trim, UrbanBuildingMesh car,
            UrbanBuildingMesh glass, UrbanBuildingMesh dark, float minX, float maxX, float minZ, float maxZ, float eave)
        {
            if (polygon.Length != 4)
            {
                throw new ArgumentException("車1台用カーポートには長方形の4頂点を指定してください。");
            }
            var expected = new HashSet<Vector2>
            {
                new Vector2(minX, minZ), new Vector2(maxX, minZ),
                new Vector2(maxX, maxZ), new Vector2(minX, maxZ)
            };
            foreach (Vector2 point in polygon)
            {
                if (!expected.Contains(point))
                {
                    throw new ArgumentException("カーポートの輪郭はX/Z軸に沿う長方形にしてください。");
                }
                Vector3 column = new Vector3(Mathf.Lerp(point.x, (minX + maxX) * 0.5f, 0.09f),
                    (eave - 0.07f) * 0.5f, Mathf.Lerp(point.y, (minZ + maxZ) * 0.5f, 0.07f));
                trim.Box(column, new Vector3(0.065f, eave - 0.07f, 0.065f), Quaternion.identity);
            }
            float width = (maxX - minX) * 0.68f;
            float length = Mathf.Min((maxZ - minZ) * 0.78f, width * 2.25f);
            float bodyHeight = Mathf.Min(width * 0.65f, (eave - 0.1f) * 0.83f);
            float x = (minX + maxX) * 0.5f;
            float z = (minZ + maxZ) * 0.5f;
            car.Box(new Vector3(x, bodyHeight * 0.32f, z), new Vector3(width, bodyHeight * 0.4f, length), Quaternion.identity);
            car.Box(new Vector3(x, bodyHeight * 0.74f, z + length * 0.06f),
                new Vector3(width * 0.82f, bodyHeight * 0.44f, length * 0.48f), Quaternion.identity);
            glass.Box(new Vector3(x, bodyHeight * 0.75f, z + length * 0.06f),
                new Vector3(width * 0.83f, bodyHeight * 0.30f, length * 0.49f), Quaternion.identity);
            car.Box(new Vector3(x, bodyHeight * 0.98f, z + length * 0.06f),
                new Vector3(width * 0.85f, bodyHeight * 0.07f, length * 0.51f), Quaternion.identity);
            foreach (float side in new[] { -1.0f, 1.0f })
            {
                foreach (float axle in new[] { -0.3f, 0.3f })
                {
                    dark.Box(new Vector3(x + side * width * 0.46f, bodyHeight * 0.19f, z + length * axle),
                        new Vector3(width * 0.15f, bodyHeight * 0.38f, bodyHeight * 0.38f), Quaternion.identity);
                }
                trim.Box(new Vector3(x, bodyHeight * 0.35f, z + length * side * 0.5f),
                    new Vector3(width * 0.8f, bodyHeight * 0.08f, 0.025f), Quaternion.identity);
            }
        }

        /// <summary>
        /// メッシュを永続化し、外観と必要な衝突形状へ共用します。
        /// </summary>
        internal static void AddMesh(UrbanBuildingMesh builder, string name, Color color, string surface,
            string folder, Transform visuals, Transform collision, bool collides)
        {
            Mesh saved = SaveMesh(builder, name, folder);
            if (saved == null)
            {
                return;
            }
            var visual = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(visuals, false);
            visual.GetComponent<MeshFilter>().sharedMesh = saved;
            visual.GetComponent<MeshRenderer>().sharedMaterial = Material(color, surface);
            if (collides)
            {
                var collider = new GameObject(name, typeof(MeshCollider));
                collider.transform.SetParent(collision, false);
                collider.layer = LayerMask.NameToLayer("Wall");
                collider.GetComponent<MeshCollider>().sharedMesh = saved;
            }
        }

        /// <summary>
        /// 空でないメッシュを同じアセット参照を保ちながら保存します。
        /// </summary>
        internal static Mesh SaveMesh(UrbanBuildingMesh builder, string name, string folder)
        {
            Mesh mesh = builder.Create(name);
            if (mesh.vertexCount == 0)
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                return null;
            }
            string meshPath = $"{folder}/{name}.asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(mesh, meshPath);
                saved = mesh;
            }
            else
            {
                saved.Clear();
                saved.indexFormat = mesh.indexFormat;
                saved.vertices = mesh.vertices;
                saved.uv = mesh.uv;
                saved.triangles = mesh.triangles;
                saved.normals = mesh.normals;
                saved.bounds = mesh.bounds;
                saved.UploadMeshData(false);
                EditorUtility.SetDirty(saved);
                AssetDatabase.SaveAssetIfDirty(saved);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            return saved;
        }

        /// <summary>
        /// 共通テクスチャを使用するマテリアルを作成または取得します。
        /// </summary>
        internal static Material Material(Color color, string surface)
        {
            string folder = $"{k_Output}/Shared";
            Directory.CreateDirectory(folder);
            string texturePath = $"{folder}/{surface}.png";
            if (!File.Exists(texturePath))
            {
                var texture = new Texture2D(128, 128, TextureFormat.RGBA32, false);
                for (int y = 0; y < 128; y++)
                {
                    for (int x = 0; x < 128; x++)
                    {
                        float value = 1;
                        if (surface == "Stucco")
                        {
                            value = 0.88f + 0.12f * Mathf.PerlinNoise(x * 0.6f, y * 0.6f);
                        }
                        else if (surface == "Metal")
                        {
                            value = x % 16 < 2 ? 0.73f : 0.97f;
                        }
                        else if (surface == "Roof")
                        {
                            value = y % 32 < 2 || (x + (y / 32 % 2) * 16) % 32 < 2 ? 0.7f : 0.98f;
                        }
                        else if (surface == "Membrane")
                        {
                            value = x % 64 < 1 ? 0.86f : 0.94f + Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.04f;
                        }
                        else if (surface == "Wood")
                        {
                            value = 0.88f + Mathf.PerlinNoise(x * 0.4f, y * 0.025f) * 0.12f;
                        }
                        texture.SetPixel(x, y, new Color(value, value, value));
                    }
                }
                texture.Apply();
                File.WriteAllBytes(texturePath, texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(texturePath);
                var importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
            string materialPath = $"{folder}/{surface}-{ColorUtility.ToHtmlStringRGB(color)}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    throw new InvalidOperationException("URP/Litシェーダーが見つかりません。");
                }
                material = new Material(shader);
                material.SetColor("_BaseColor", color);
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material.SetFloat("_Smoothness", surface == "Glass" ? 0.7f : 0.18f);
                material.SetFloat("_Metallic", surface == "Metal" ? 0.35f : 0);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            return material;
        }
    }
}
