using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 既存マップの不整形輪郭に合わせて市街地の外観と屋根の衝突形状を作成します。
    /// </summary>
    internal static class UrbanMapBuildingGenerator
    {
        /// <summary>
        /// 街区内で繰り返し使用する外壁色です。
        /// </summary>
        private static readonly Color[] s_walls =
        {
            new Color(.79f, .74f, .63f), new Color(.70f, .75f, .72f),
            new Color(.83f, .81f, .74f), new Color(.62f, .68f, .72f),
            new Color(.73f, .62f, .53f)
        };

        /// <summary>
        /// 瓦・金属屋根の共通色です。
        /// </summary>
        private static readonly Color[] s_roofs =
        {
            new Color(.24f, .32f, .36f), new Color(.45f, .27f, .21f),
            new Color(.30f, .36f, .30f)
        };

        /// <summary>
        /// 片側の建物だけを生成します。対になる側は同じPrefabを180度回転して使用します。
        /// </summary>
        internal static GameObject Generate(UrbanMapBuilding source, int number,
            string outputFolder = UrbanBattleMapGenerator.k_Output)
        {
            string folder = $"{outputFolder}/Building{number:00}";
            System.IO.Directory.CreateDirectory(folder);
            Vector2[] roofPolygon = UrbanBuildingMesh.Normalize(source.Polygon.Select(point => point - source.Center).ToArray());
            Vector2[] wallPolygon = roofPolygon.Select(point => point * .86f).ToArray();
            float minX = roofPolygon.Min(point => point.x);
            float maxX = roofPolygon.Max(point => point.x);
            float half = (maxX - minX) * .5f;
            float middle = (maxX + minX) * .5f;
            bool garage = source.Level == 1;
            bool pitched = source.Level == 2;
            bool warehouse = !garage && !pitched && number % 4 == 2;
            UrbanBuildingKind kind = garage ? UrbanBuildingKind.Carport : pitched ? UrbanBuildingKind.House : UrbanBuildingKind.Apartment;
            UrbanBuildingDefinition definition = AssetDatabase.LoadAssetAtPath<UrbanBuildingDefinition>($"Assets/Art/Buildings/Definitions/{kind}.asset");
            if (definition == null)
            {
                throw new InvalidOperationException($"建物の基準定義がありません: {kind}");
            }
            float peak = definition.Height * definition.CellSize * (garage || pitched ? 1 : (float)source.Level / definition.Levels);
            float rise = garage || pitched ? definition.RoofRise * definition.CellSize : 0;
            Func<float, float> roofTop = x => peak - rise *
                (garage ? Mathf.Pow((x - middle) / half, 2) : Mathf.Abs((x - middle) / half));
            var walls = new UrbanBuildingMesh();
            var roof = new UrbanBuildingMesh();
            var frame = new UrbanBuildingMesh();
            var glass = new UrbanBuildingMesh();
            var metal = new UrbanBuildingMesh();
            var car = new UrbanBuildingMesh();
            var balcony = new UrbanBuildingMesh();
            var rooftop = new UrbanBuildingMesh();
            roof.Extrude(roofPolygon, roofTop, x => roofTop(x) - .60f, minX, maxX, garage ? 24 : 2);
            if (garage)
            {
                BuildCarport(wallPolygon, frame, car, glass, metal, peak - rise);
            }
            else
            {
                walls.Extrude(wallPolygon, x => roofTop(x) - .6f, x => 0, minX, maxX, 2);
                BuildFacade(wallPolygon, roofPolygon, source.Level, peak - rise - .8f,
                    warehouse, frame, glass, metal, balcony);
                if (!pitched)
                {
                    BuildRooftop(source, wallPolygon, peak, rooftop, metal);
                }
            }
            Scene scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject($"{(garage ? "Carport" : pitched ? "House" : warehouse ? "Warehouse" : "Apartment")}_{number:00}");
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                Transform visuals = new GameObject("Visuals").transform;
                visuals.SetParent(root.transform, false);
                Transform collision = new GameObject("Collision").transform;
                collision.SetParent(root.transform, false);
                Color wallColor = s_walls[(number / 3) % s_walls.Length];
                Color roofColor = garage ? new Color(.38f, .48f, .46f) : pitched ?
                    s_roofs[(number / 4) % s_roofs.Length] : new Color(.52f, .55f, .55f);
                UrbanBuildingGenerator.AddMesh(walls, "Walls", wallColor, "Stucco", folder, visuals, collision, true);
                UrbanBuildingGenerator.AddMesh(roof, "Roof", roofColor, pitched ? "Roof" : garage ? "Metal" : "Membrane", folder, visuals, collision, true);
                UrbanBuildingGenerator.AddMesh(frame, "Frames", new Color(.78f, .80f, .77f), "Plain", folder, visuals, collision, garage);
                UrbanBuildingGenerator.AddMesh(glass, "Glass", new Color(.13f, .30f, .37f), "Glass", folder, visuals, collision, false);
                UrbanBuildingGenerator.AddMesh(metal, "Metal", new Color(.26f, .30f, .32f), "Metal", folder, visuals, collision, false);
                UrbanBuildingGenerator.AddMesh(balcony, "Balconies", new Color(.70f, .69f, .63f), "Stucco", folder, visuals, collision, true);
                UrbanBuildingGenerator.AddMesh(car, "Car", s_roofs[number % s_roofs.Length], "Plain", folder, visuals, collision, false);
                UrbanBuildingGenerator.AddMesh(rooftop, "RoofStructures", wallColor, "Stucco", folder, visuals, collision, true);
                return PrefabUtility.SaveAsPrefabAsset(root, $"{folder}/Building.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 壁のない柱と湾曲屋根の下に、一台分の車を納めます。
        /// </summary>
        private static void BuildCarport(Vector2[] polygon, UrbanBuildingMesh pillars,
            UrbanBuildingMesh car, UrbanBuildingMesh glass, UrbanBuildingMesh detail, float eave)
        {
            foreach (Vector2 point in polygon)
            {
                pillars.Box(new Vector3(point.x, (eave - .7f) * .5f, point.y),
                    new Vector3(.34f, eave - .7f, .34f), Quaternion.identity);
            }
            float width = polygon.Max(p => p.x) - polygon.Min(p => p.x);
            float length = polygon.Max(p => p.y) - polygon.Min(p => p.y);
            Vector2 center = new Vector2((polygon.Min(p => p.x) + polygon.Max(p => p.x)) * .5f,
                (polygon.Min(p => p.y) + polygon.Max(p => p.y)) * .5f);
            Quaternion rotation = width > length ? Quaternion.Euler(0, 90, 0) : Quaternion.identity;
            Vector3 origin = new Vector3(center.x, 0, center.y);
            float carWidth = Mathf.Min(5.6f, Mathf.Min(width, length) * .67f);
            float carLength = Mathf.Min(13.8f, Mathf.Max(width, length) * .72f);
            car.Box(origin + Vector3.up * 1.8f, new Vector3(carWidth, 2.1f, carLength), rotation);
            glass.Box(origin + Vector3.up * 3.3f, new Vector3(carWidth * .86f, 1.4f, carLength * .53f), rotation);
            car.Box(origin + Vector3.up * 4.05f, new Vector3(carWidth * .88f, .24f, carLength * .54f), rotation);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float end in new[] { -1f, 1f })
                {
                    detail.Box(origin + rotation * new Vector3(side * carWidth * .48f, .9f, end * carLength * .32f),
                        new Vector3(.65f, 1.7f, 1.7f), rotation);
                }
            }
        }

        /// <summary>
        /// 長い壁面を正面に選び、住戸ごとの開口と手すり付きバルコニーを配置します。
        /// </summary>
        private static void BuildFacade(Vector2[] polygon, Vector2[] roofPolygon, int levels, float ceiling, bool warehouse,
            UrbanBuildingMesh frame, UrbanBuildingMesh glass, UrbanBuildingMesh metal, UrbanBuildingMesh decks)
        {
            int front = Enumerable.Range(0, polygon.Length)
                .OrderByDescending(index => Vector2.Distance(polygon[index], polygon[(index + 1) % polygon.Length])).First();
            float floorHeight = ceiling / levels;
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                Vector2 direction = (b - a).normalized;
                Vector2 normal = new Vector2(direction.y, -direction.x);
                float length = Vector2.Distance(a, b);
                if (length < 4.8f)
                {
                    continue;
                }
                Quaternion rotation = Quaternion.LookRotation(new Vector3(normal.x, 0, normal.y));
                int bays = Mathf.Max(1, Mathf.FloorToInt(length / (warehouse ? 10 : 7)));
                for (int floor = 0; floor < levels; floor++)
                {
                    for (int bay = 0; bay < bays; bay++)
                    {
                        Vector2 point = Vector2.Lerp(a, b, (bay + .5f) / bays);
                        Vector3 origin = new Vector3(point.x, floor * floorHeight, point.y);
                        bool entry = edge == front && floor == 0 && bay == 0;
                        float bayWidth = length / bays - 1.4f;
                        float balconyWidth = Mathf.Min(4.6f, bayWidth) + .9f;
                        float balconyDepth = edge == front && floor > 0 && !warehouse
                            ? GetBalconyDepth(roofPolygon, point, direction, normal, balconyWidth)
                            : 0;
                        bool hasBalcony = balconyDepth > 0;
                        float width = Mathf.Min(hasBalcony ? 4.6f : entry ? 2.5f : 3.0f, bayWidth);
                        float height = (hasBalcony || entry) ? floorHeight * .72f : floorHeight * .34f;
                        float sill = (hasBalcony || entry) ? .12f : floorHeight * .36f;
                        AddOpening(origin + Vector3.up * (sill + height * .5f), width, height, rotation, frame, glass, metal);
                        if (hasBalcony)
                        {
                            AddBalcony(origin, balconyWidth, balconyDepth, rotation, decks, metal);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// マスの接地判定に使うバルコニーの床が屋根の輪郭に収まる奥行きを取得します。
        /// </summary>
        private static float GetBalconyDepth(Vector2[] roofPolygon, Vector2 origin,
            Vector2 alongWall, Vector2 outward, float width)
        {
            Vector2 halfWidth = alongWall * (width * .5f + .1f);
            for (float depth = 2.6f; depth >= 1f; depth -= .2f)
            {
                Vector2 edge = origin + outward * (depth + .1f);
                if (UrbanMapSurvey.Contains(roofPolygon, edge - halfWidth) &&
                    UrbanMapSurvey.Contains(roofPolygon, edge) &&
                    UrbanMapSurvey.Contains(roofPolygon, edge + halfWidth))
                {
                    return depth;
                }
            }

            return 0;
        }

        /// <summary>
        /// 壁面の前にガラスと四辺の枠を配置します。
        /// </summary>
        private static void AddOpening(Vector3 center, float width, float height, Quaternion rotation,
            UrbanBuildingMesh frame, UrbanBuildingMesh glass, UrbanBuildingMesh detail)
        {
            Vector3 outward = rotation * Vector3.forward;
            glass.Box(center + outward * .07f, new Vector3(width, height, .12f), rotation);
            foreach (float side in new[] { -1f, 1f })
            {
                frame.Box(center + rotation * new Vector3(side * width * .5f, 0, .17f), new Vector3(.14f, height + .16f, .18f), rotation);
                frame.Box(center + rotation * new Vector3(0, side * height * .5f, .17f), new Vector3(width, .14f, .18f), rotation);
            }
            detail.Box(center + outward * .20f, new Vector3(.10f, height, .12f), rotation);
        }

        /// <summary>
        /// 掃き出し戸の外側に床と正面・両側面の手すりを配置します。
        /// </summary>
        private static void AddBalcony(Vector3 origin, float width, float depth, Quaternion rotation,
            UrbanBuildingMesh decks, UrbanBuildingMesh rails)
        {
            decks.Box(origin + rotation * new Vector3(0, -.12f, depth * .5f), new Vector3(width, .24f, depth), rotation);
            float guardHeight = 2.7f;
            foreach (float height in new[] { .35f, guardHeight })
            {
                rails.Box(origin + rotation * new Vector3(0, height, depth), new Vector3(width, .12f, .12f), rotation);
                foreach (float side in new[] { -1f, 1f })
                {
                    rails.Box(origin + rotation * new Vector3(side * width * .5f, height, depth * .5f),
                        new Vector3(.12f, .12f, depth), rotation);
                }
            }
            int bars = Mathf.CeilToInt(width / .4f);
            for (int bar = 0; bar <= bars; bar++)
            {
                rails.Box(origin + rotation * new Vector3(Mathf.Lerp(-width * .5f, width * .5f, (float)bar / bars), guardHeight * .5f, depth),
                    new Vector3(.08f, guardHeight, .08f), rotation);
            }
            for (float z = .2f; z < depth; z += .4f)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    rails.Box(origin + rotation * new Vector3(side * width * .5f, guardHeight * .5f, z),
                        new Vector3(.08f, guardHeight, .08f), rotation);
                }
            }
        }

        /// <summary>
        /// マス中心を避けて階段室と換気設備を設け、陸屋根の縁に低い笠木を設けます。
        /// </summary>
        private static void BuildRooftop(UrbanMapBuilding source, Vector2[] polygon, float height,
            UrbanBuildingMesh structures, UrbanBuildingMesh detail)
        {
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                Vector2 d = b - a;
                detail.Box(new Vector3((a.x + b.x) * .5f, height + .35f, (a.y + b.y) * .5f),
                    new Vector3(d.magnitude, .7f, .25f), Quaternion.LookRotation(new Vector3(-d.y, 0, d.x)));
            }
            for (float x = polygon.Min(p => p.x) + 3; x < polygon.Max(p => p.x) - 3; x += 2)
            {
                for (float z = polygon.Min(p => p.y) + 3; z < polygon.Max(p => p.y) - 3; z += 2)
                {
                    Vector2 candidate = new Vector2(x, z);
                    if (new[] { new Vector2(-2.5f, -2), new Vector2(-2.5f, 2), new Vector2(2.5f, -2), new Vector2(2.5f, 2) }
                        .Any(offset => !UrbanMapSurvey.Contains(polygon, candidate + offset)))
                    {
                        continue;
                    }
                    if (source.Cells.Any(cell =>
                        Vector2.Distance(UrbanBattleMapGenerator.CellPosition(cell) - source.Center, candidate) < 6.2f))
                    {
                        continue;
                    }
                    structures.Box(new Vector3(x, height + 2.8f, z), new Vector3(4.5f, 5.6f, 3.5f), Quaternion.identity);
                    detail.Box(new Vector3(x, height + 5.7f, z), new Vector3(4.9f, .2f, 3.9f), Quaternion.identity);
                    detail.Box(new Vector3(x, height + 2.4f, z + 1.8f), new Vector3(1.8f, 4.8f, .10f), Quaternion.identity);
                    return;
                }
            }
        }
    }
}
