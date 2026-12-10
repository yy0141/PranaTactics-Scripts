using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    internal static partial class UrbanMapStreets
    {
        /// <summary>
        /// 中央の対を起点に、同じ側へ横断歩道を追加するときの最小間隔です。
        /// </summary>
        private const float k_MinCrosswalkSpacing = 34f;

        /// <summary>
        /// マクロ画面とミニマップで使う従来の横断歩道間隔です。
        /// </summary>
        private const float k_MapCrosswalkSpacing = 12f;

        private enum StreetSurface
        {
            Ground,
            Avenue,
            Local,
            Alley
        }

        private readonly struct StreetSegment
        {
            public readonly Vector2 Start;
            public readonly Vector2 End;
            public readonly UrbanStreetKind Kind;
            public readonly float HalfWidth;

            public StreetSegment(Vector2 start, Vector2 end, UrbanStreetRoute route)
            {
                Start = start;
                End = end;
                Kind = route.Kind;
                HalfWidth = route.Width * .5f;
            }
        }

        /// <summary>
        /// 道路中心線と建物の輪郭から舗装を切り分け、実際の分岐へ道路設備を配置します。
        /// </summary>
        private static void BuildNeighborhood(UrbanMapSnapshot source, Transform root, string folder,
            UrbanBuildingMesh groundMesh, List<Vector2[]> polygons, Bounds[] bounds)
        {
            Vector2 center = source.Center;
            float ground = source.GroundHeight;
            var segments = new List<StreetSegment>();
            foreach (UrbanStreetRoute route in source.StreetRoutes)
            {
                for (int index = 1; index < route.Points.Length; index++)
                {
                    Vector2 start = route.Points[index - 1];
                    Vector2 end = route.Points[index];
                    segments.Add(new StreetSegment(start, end, route));
                    segments.Add(new StreetSegment(center * 2 - start, center * 2 - end, route));
                }
            }

            var surfaces = new StreetSurface[k_Width, k_Depth];
            var sidewalks = new bool[k_Width, k_Depth];
            for (int x = 0; x < k_Width; x++)
            {
                for (int z = 0; z < k_Depth / 2; z++)
                {
                    Vector2 point = center + new Vector2(x - k_Width * .5f + .5f, z - k_Depth * .5f + .5f);
                    float clearance = Distance(polygons, bounds, point);
                    if (clearance <= .75f)
                    {
                        continue;
                    }

                    StreetSurface surface = GetStreetSurface(segments, point, out bool hasShoulder);
                    bool sidewalk = surface == StreetSurface.Ground && (hasShoulder || clearance < 2.8f);
                    surfaces[x, z] = surfaces[k_Width - 1 - x, k_Depth - 1 - z] = surface;
                    sidewalks[x, z] = sidewalks[k_Width - 1 - x, k_Depth - 1 - z] = sidewalk;
                }
            }

            var pavement = new UrbanBuildingMesh();
            var curb = new UrbanBuildingMesh();
            var paint = new UrbanBuildingMesh();
            var iron = new UrbanBuildingMesh();
            AddSidewalkMeshes(sidewalks, center, ground, pavement);
            AddAvenueCurbs(sidewalks, surfaces, center, ground, curb);
            AddAvenueMarkings(source, paint, k_MinCrosswalkSpacing);
            AddNeighborhoodManholes(source, surfaces, iron);

            Transform collision = new GameObject("StreetCollision").transform;
            collision.SetParent(root, false);
            UrbanBuildingGenerator.AddMesh(groundMesh, "RoadAsphalt", new Color(.33f, .32f, .30f),
                "Stucco", folder, root, collision, true);
            AddStreetPaving(StreetSurface.Avenue, "RoadAvenue", new Color(.16f, .18f, .19f));
            AddStreetPaving(StreetSurface.Local, "RoadLocal", new Color(.23f, .25f, .25f));
            AddStreetPaving(StreetSurface.Alley, "RoadAlley", new Color(.42f, .39f, .34f));
            UrbanBuildingGenerator.AddMesh(pavement, "RoadSidewalk", new Color(.53f, .51f, .46f),
                "Membrane", folder, root, collision, true);
            UrbanBuildingGenerator.AddMesh(curb, "RoadCurbs", new Color(.69f, .66f, .60f),
                "Plain", folder, root, collision, true);
            UrbanBuildingGenerator.AddMesh(paint, "RoadMarkings", new Color(.89f, .88f, .79f),
                "Plain", folder, root, collision, false);
            UrbanBuildingGenerator.AddMesh(iron, "RoadManholes", new Color(.20f, .21f, .21f),
                "Metal", folder, root, collision, false);

            void AddStreetPaving(StreetSurface surface, string name, Color color)
            {
                UrbanBuildingMesh paving = BuildPaving(surfaces, surface, center, ground + .012f);
                UrbanBuildingGenerator.AddMesh(paving, name, color, "Stucco", folder, root, collision, false);
            }
        }

        /// <summary>
        /// 大通りの舗装と歩道が直接接する境界だけを縁石でつなぎます。
        /// </summary>
        private static void AddAvenueCurbs(bool[,] sidewalks, StreetSurface[,] surfaces, Vector2 center,
            float ground, UrbanBuildingMesh curb)
        {
            Vector2 origin = center - new Vector2(k_Width * .5f, k_Depth * .5f);
            for (int axis = 0; axis < 2; axis++)
            {
                bool alongDepth = axis == 0;
                int across = alongDepth ? k_Width : k_Depth;
                int along = alongDepth ? k_Depth : k_Width;
                for (int edge = 1; edge < across; edge++)
                {
                    int start = -1;
                    for (int line = 0; line <= along; line++)
                    {
                        bool boundary = line < along && (alongDepth
                            ? IsAvenueBoundary(sidewalks, surfaces, edge - 1, line, edge, line)
                            : IsAvenueBoundary(sidewalks, surfaces, line, edge - 1, line, edge));
                        if (boundary && start < 0)
                        {
                            start = line;
                        }
                        else if (!boundary && start >= 0)
                        {
                            float length = line - start;
                            float midpoint = (start + line) * .5f;
                            Vector3 position = alongDepth
                                ? new Vector3(origin.x + edge, ground + .225f, origin.y + midpoint)
                                : new Vector3(origin.x + midpoint, ground + .225f, origin.y + edge);
                            Vector3 size = alongDepth ? new Vector3(.18f, .45f, length) : new Vector3(length, .45f, .18f);
                            curb.Box(position, size, Quaternion.identity);
                            start = -1;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 指定した舗装セルの一方が大通りで、もう一方が歩道かを判定します。
        /// </summary>
        private static bool IsAvenueBoundary(bool[,] sidewalks, StreetSurface[,] surfaces,
            int firstX, int firstZ, int secondX, int secondZ)
        {
            return (sidewalks[firstX, firstZ] && surfaces[secondX, secondZ] == StreetSurface.Avenue) ||
                (sidewalks[secondX, secondZ] && surfaces[firstX, firstZ] == StreetSurface.Avenue);
        }

        /// <summary>
        /// 住宅街の地図用に、従来の横断歩道配置を持つ道路標示を保存します。
        /// </summary>
        internal static Mesh SaveMapMarkings(UrbanMapSnapshot source, string folder)
        {
            if (source.StreetRoutes is not { Length: > 0 })
            {
                return null;
            }

            var paint = new UrbanBuildingMesh();
            AddAvenueMarkings(source, paint, k_MapCrosswalkSpacing);
            return UrbanBuildingGenerator.SaveMesh(paint, "MapRoadMarkings", folder);
        }

        /// <summary>
        /// 複数の道路が重なる場所は大通り、区画道路、路地の順に優先します。
        /// </summary>
        private static StreetSurface GetStreetSurface(List<StreetSegment> segments, Vector2 point, out bool hasShoulder)
        {
            StreetSurface surface = StreetSurface.Ground;
            hasShoulder = false;
            foreach (StreetSegment segment in segments)
            {
                float shoulder = segment.Kind == UrbanStreetKind.Avenue ? 2f : segment.HalfWidth >= 2.75f ? 1f : 0;
                float reach = segment.HalfWidth + shoulder;
                if (point.x < Mathf.Min(segment.Start.x, segment.End.x) - reach ||
                    point.x > Mathf.Max(segment.Start.x, segment.End.x) + reach ||
                    point.y < Mathf.Min(segment.Start.y, segment.End.y) - reach ||
                    point.y > Mathf.Max(segment.Start.y, segment.End.y) + reach)
                {
                    continue;
                }

                Vector2 delta = segment.End - segment.Start;
                float along = Mathf.Clamp01(Vector2.Dot(point - segment.Start, delta) / delta.sqrMagnitude);
                float distance = (point - (segment.Start + delta * along)).sqrMagnitude;
                if (distance <= segment.HalfWidth * segment.HalfWidth)
                {
                    StreetSurface candidate = (StreetSurface)((int)segment.Kind + 1);
                    if (surface == StreetSurface.Ground || candidate < surface)
                    {
                        surface = candidate;
                    }
                }
                else if (distance <= reach * reach)
                {
                    hasShoulder = true;
                }
            }

            return surface;
        }

        /// <summary>
        /// 同じ舗装の連続区間をまとめ、接地判定用の地面の上に貼ります。
        /// </summary>
        private static UrbanBuildingMesh BuildPaving(StreetSurface[,] surfaces, StreetSurface surface, Vector2 center, float height)
        {
            var paving = new UrbanBuildingMesh();
            Vector2 origin = center - new Vector2(k_Width * .5f, k_Depth * .5f);
            for (int z = 0; z < k_Depth; z++)
            {
                int start = -1;
                for (int x = 0; x <= k_Width; x++)
                {
                    if (x < k_Width && surfaces[x, z] == surface)
                    {
                        if (start < 0)
                        {
                            start = x;
                        }
                    }
                    else if (start >= 0)
                    {
                        float left = origin.x + start;
                        float right = origin.x + x;
                        float near = origin.y + z;
                        paving.Quad(new Vector3(left, height, near), new Vector3(left, height, near + 1),
                            new Vector3(right, height, near + 1), new Vector3(right, height, near));
                        start = -1;
                    }
                }
            }

            return paving;
        }

        /// <summary>
        /// 大通りの側線を実際の分岐で開け、幅のある交差点へ横断歩道を設置します。
        /// </summary>
        private static void AddAvenueMarkings(UrbanMapSnapshot source, UrbanBuildingMesh paint, float crosswalkSpacing)
        {
            Vector2 center = source.Center;
            float height = source.GroundHeight + .025f;
            float halfWidth = source.StreetRoutes.First(route => route.Kind == UrbanStreetKind.Avenue).Width * .5f;
            var openings = new List<(float Side, float Along, float HalfWidth)>();
            foreach (UrbanStreetRoute route in source.StreetRoutes.Where(route => route.Kind == UrbanStreetKind.Local))
            {
                Vector2 start = route.Points[0];
                Vector2 end = route.Points[route.Points.Length - 1];
                if (Mathf.Abs(start.x - center.x) < .01f)
                {
                    openings.Add((Mathf.Sign(route.Points[1].x - start.x), start.y - center.y, route.Width * .5f));
                }
                if (Mathf.Abs(end.x - center.x) < .01f)
                {
                    openings.Add((Mathf.Sign(route.Points[route.Points.Length - 2].x - end.x), end.y - center.y, route.Width * .5f));
                }
            }

            var junctions = openings.Select(opening => Mathf.Abs(opening.Along)).OrderBy(value => value).ToList();
            for (float along = -k_Depth * .5f + 6; along < 0; along += 9)
            {
                if (!junctions.Any(junction => Mathf.Abs(junction + along) < 5f))
                {
                    PairBox(paint, center, new Vector3(center.x, height, center.y + along), new Vector3(.23f, .022f, 4.8f));
                }
            }
            foreach (float side in new[] { -1f, 1f })
            {
                for (float along = -k_Depth * .5f + 4; along < 0; along += 2)
                {
                    bool isOpening = openings.Any(opening =>
                        (opening.Side == side && Mathf.Abs(opening.Along - along) < opening.HalfWidth + 1.5f) ||
                        (opening.Side == -side && Mathf.Abs(opening.Along + along) < opening.HalfWidth + 1.5f));
                    if (!isOpening)
                    {
                        Vector3 position = new Vector3(center.x + side * (halfWidth - 1.1f), height, center.y + along);
                        PairBox(paint, center, position, new Vector3(.18f, .022f, 2f));
                    }
                }
            }
            float lastCrosswalk = float.NegativeInfinity;
            foreach (float junction in openings.Where(opening => opening.HalfWidth >= 2.75f)
                .Select(opening => Mathf.Abs(opening.Along)).OrderBy(value => value))
            {
                if (junction - lastCrosswalk < crosswalkSpacing)
                {
                    continue;
                }
                for (float x = -halfWidth + 2f; x < halfWidth - 1f; x += 1.6f)
                {
                    PairBox(paint, center, new Vector3(center.x + x, height + .005f, center.y - junction),
                        new Vector3(.72f, .022f, 3.2f));
                }
                lastCrosswalk = junction;
            }
        }

        /// <summary>
        /// 区画道路と路地の中心線上で、他の蓋から離れた舗装にマンホールを設置します。
        /// </summary>
        private static void AddNeighborhoodManholes(UrbanMapSnapshot source, StreetSurface[,] surfaces, UrbanBuildingMesh iron)
        {
            Vector2 center = source.Center;
            var placed = new List<Vector2>();
            foreach (UrbanStreetRoute route in source.StreetRoutes.Where(route => route.Kind != UrbanStreetKind.Avenue))
            {
                for (int index = 1; index < route.Points.Length; index++)
                {
                    Vector2 start = route.Points[index - 1];
                    Vector2 delta = route.Points[index] - start;
                    float length = delta.magnitude;
                    for (float distance = 9f; distance < length - 6f; distance += 24f)
                    {
                        Vector2 point = start + delta * (distance / length);
                        Vector2 mirror = center * 2 - point;
                        Vector2 offset = point - center;
                        int x = Mathf.FloorToInt(offset.x + k_Width * .5f);
                        int z = Mathf.FloorToInt(offset.y + k_Depth * .5f);
                        if (x < 0 || x >= k_Width || z < 0 || z >= k_Depth ||
                            surfaces[x, z] != (StreetSurface)((int)route.Kind + 1) ||
                            placed.Any(other => (other - point).sqrMagnitude < 100f || (other - mirror).sqrMagnitude < 100f))
                        {
                            continue;
                        }

                        float height = source.GroundHeight + .031f;
                        foreach (Vector2 position in new[] { point, mirror })
                        {
                            iron.Cylinder(new Vector3(position.x, height, position.y), .7f, .04f, 16);
                        }
                        for (int line = -2; line <= 2; line++)
                        {
                            PairBox(iron, center, new Vector3(point.x + line * .18f, height + .02f, point.y),
                                new Vector3(.045f, .014f, .85f));
                        }
                        placed.Add(point);
                    }
                }
            }
        }
    }
}
