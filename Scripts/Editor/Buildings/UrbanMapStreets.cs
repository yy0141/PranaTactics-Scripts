using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 建物沿いの歩道と大通りの縁石を作成し、道路標示を点対称に配置します。
    /// </summary>
    internal static partial class UrbanMapStreets
    {
        private const int k_Width = 360;
        private const int k_Depth = 396;

        /// <summary>
        /// 地面と歩道を合成し、点対称な道路設備を配置します。
        /// </summary>
        internal static void Build(UrbanMapSnapshot source, Transform root, string folder)
        {
            var asphalt = new UrbanBuildingMesh();
            var pavement = new UrbanBuildingMesh();
            var paint = new UrbanBuildingMesh();
            var iron = new UrbanBuildingMesh();
            Vector2 center = source.Center;
            float ground = source.GroundHeight;
            const int width = k_Width;
            const int depth = k_Depth;
            float asphaltHalfWidth = width * .5f;
            for (int side = -1; side <= 1; side += 2)
            {
                asphalt.Box(new Vector3(center.x + side * asphaltHalfWidth * .5f, ground - .2f, center.y),
                    new Vector3(asphaltHalfWidth, .4f, depth), Quaternion.identity);
            }
            List<Vector2[]> polygons = source.Buildings.Where(b => b.Id.StartsWith("Left-half/"))
                .SelectMany(b => new[] { b.Polygon, b.Polygon.Select(p => center * 2 - p).ToArray() }).ToList();
            Bounds[] bounds = polygons.Select(p =>
            {
                var box = new Bounds(new Vector3(p[0].x, 0, p[0].y), Vector3.zero);
                foreach (Vector2 point in p)
                {
                    box.Encapsulate(new Vector3(point.x, 0, point.y));
                }
                box.Expand(8);
                return box;
            }).ToArray();
            if (source.StreetRoutes is { Length: > 0 })
            {
                BuildNeighborhood(source, root, folder, asphalt, polygons, bounds);
                return;
            }
            var sidewalks = new bool[width, depth];
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < depth / 2; z++)
                {
                    Vector2 point = center + new Vector2(x - width * .5f + .5f, z - depth * .5f + .5f);
                    float distance = Distance(polygons, bounds, point);
                    bool value = distance > .05f && distance < 2.8f;
                    sidewalks[x, z] = value;
                    sidewalks[width - 1 - x, depth - 1 - z] = value;
                }
            }
            AddSidewalkMeshes(sidewalks, center, ground, pavement);
            for (float z = -180; z < 0; z += 12)
            {
                if (Mathf.Abs(z) < 18)
                {
                    continue;
                }
                PairBox(paint, center, new Vector3(center.x, ground + .025f, center.y + z), new Vector3(.22f, .025f, 5));
            }
            for (float x = -156; x < 0; x += 12)
            {
                if (Mathf.Abs(x) < 22)
                {
                    continue;
                }
                PairBox(paint, center, new Vector3(center.x + x, ground + .025f, center.y), new Vector3(5, .025f, .22f));
            }
            foreach (float side in new[] { -1f, 1f })
            {
                for (float z = -188; z < -18; z += 4)
                {
                    PairBox(paint, center, new Vector3(center.x + side * 10.5f, ground + .025f, center.y + z), new Vector3(.22f, .025f, 3.8f));
                }
            }
            for (int stripe = 0; stripe < 12; stripe++)
            {
                float x = center.x - 9.5f + stripe * 1.7f;
                PairBox(paint, center, new Vector3(x, ground + .03f, center.y - 12.5f), new Vector3(.8f, .025f, 4));
            }
            for (int stripe = 0; stripe < 8; stripe++)
            {
                float z = center.y - 6 + stripe * 1.7f;
                PairBox(paint, center, new Vector3(center.x - 16, ground + .03f, z), new Vector3(4, .025f, .8f));
            }
            PairBox(paint, center, new Vector3(center.x - 5.2f, ground + .03f, center.y - 18), new Vector3(10.2f, .025f, .65f));
            PairBox(paint, center, new Vector3(center.x - 22, ground + .03f, center.y + 3.5f), new Vector3(.65f, .025f, 6));
            for (float x = -150; x <= 150; x += 25)
            {
                for (float z = -175; z < 0; z += 35)
                {
                    Vector2 point = center + new Vector2(x, z);
                    if (Distance(polygons, bounds, point) < 4.5f)
                    {
                        continue;
                    }
                    foreach (Vector2 position in new[] { point, center * 2 - point })
                    {
                        iron.Cylinder(new Vector3(position.x, ground + .035f, position.y), .85f, .05f, 20);
                        for (float line = -.45f; line < .6f; line += .23f)
                        {
                            iron.Box(new Vector3(position.x + (position == point ? line : -line), ground + .066f, position.y), new Vector3(.055f, .02f, 1), Quaternion.identity);
                        }
                    }
                }
            }
            Transform collision = new GameObject("StreetCollision").transform;
            collision.SetParent(root, false);
            UrbanBuildingGenerator.AddMesh(asphalt, "RoadAsphalt", new Color(.16f, .18f, .19f), "Stucco", folder, root, collision, true);
            UrbanBuildingGenerator.AddMesh(pavement, "RoadSidewalk", new Color(.48f, .48f, .45f), "Membrane", folder, root, collision, true);
            UrbanBuildingGenerator.AddMesh(paint, "RoadMarkings", new Color(.89f, .88f, .79f), "Plain", folder, root, collision, false);
            UrbanBuildingGenerator.AddMesh(iron, "RoadManholes", new Color(.22f, .24f, .23f), "Metal", folder, root, collision, false);
        }

        /// <summary>
        /// 連続する歩道面を長方形へまとめ、内部面の重複を減らします。
        /// </summary>
        private static void AddSidewalkMeshes(bool[,] cells, Vector2 center, float ground,
            UrbanBuildingMesh pavement)
        {
            int width = cells.GetLength(0);
            int depth = cells.GetLength(1);
            for (int z = 0; z < depth; z++)
            {
                int start = -1;
                for (int x = 0; x <= width; x++)
                {
                    bool filled = x < width && cells[x, z];
                    if (filled && start < 0)
                    {
                        start = x;
                    }
                    if (!filled && start >= 0)
                    {
                        pavement.Box(new Vector3(center.x + (start + x) * .5f - width * .5f,
                            ground + .2f, center.y + z - depth * .5f + .5f),
                            new Vector3(x - start, .4f, 1), Quaternion.identity);
                        start = -1;
                    }
                }
            }
        }

        /// <summary>
        /// 建物群までの最短距離を返します。建物内部は負数です。
        /// </summary>
        private static float Distance(List<Vector2[]> polygons, Bounds[] bounds, Vector2 point)
        {
            float best = float.PositiveInfinity;
            for (int index = 0; index < polygons.Count; index++)
            {
                if (!bounds[index].Contains(new Vector3(point.x, 0, point.y)))
                {
                    continue;
                }
                Vector2[] polygon = polygons[index];
                if (UrbanMapSurvey.Contains(polygon, point))
                {
                    return -1;
                }
                for (int edge = 0; edge < polygon.Length; edge++)
                {
                    Vector2 a = polygon[edge];
                    Vector2 d = polygon[(edge + 1) % polygon.Length] - a;
                    best = Mathf.Min(best, Vector2.Distance(point, a + d * Mathf.Clamp01(Vector2.Dot(point - a, d) / d.sqrMagnitude)));
                }
            }
            return best;
        }

        /// <summary>
        /// 路面設備を180度回転した対とともに追加します。
        /// </summary>
        private static void PairBox(UrbanBuildingMesh mesh, Vector2 center, Vector3 position, Vector3 size)
        {
            mesh.Box(position, size, Quaternion.identity);
            mesh.Box(new Vector3(center.x * 2 - position.x, position.y, center.y * 2 - position.z), size, Quaternion.identity);
        }
    }
}
