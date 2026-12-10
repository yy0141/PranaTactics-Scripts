using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 凹形輪郭の三角形分割と、建物用メッシュの頂点構築を担当します。
    /// </summary>
    internal sealed class UrbanBuildingMesh
    {
        /// <summary>
        /// 法線を面ごとに分離した頂点です。
        /// </summary>
        private readonly List<Vector3> _vertices = new();

        /// <summary>
        /// 頂点に対応するテクスチャ座標です。
        /// </summary>
        private readonly List<Vector2> _uv = new();

        /// <summary>
        /// 三角形インデックスです。
        /// </summary>
        private readonly List<int> _triangles = new();

        /// <summary>
        /// 三角形を追加します。
        /// </summary>
        internal void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            int start = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            Vector3 tangent = Mathf.Abs(normal.y) > 0.8f ? Vector3.right :
                Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 bitangent = Vector3.Cross(normal, tangent);
            foreach (Vector3 point in new[] { a, b, c })
            {
                _uv.Add(new Vector2(Vector3.Dot(point, tangent), Vector3.Dot(point, bitangent)));
            }
            _triangles.Add(start);
            _triangles.Add(start + 1);
            _triangles.Add(start + 2);
        }

        /// <summary>
        /// 四角形を追加します。
        /// </summary>
        internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(a, b, c);
            Triangle(a, c, d);
        }

        /// <summary>
        /// 任意方向の直方体を追加します。
        /// </summary>
        internal void Box(Vector3 center, Vector3 size, Quaternion rotation)
        {
            Vector3[] corners = new Vector3[8];
            for (int index = 0; index < 8; index++)
            {
                corners[index] = center + rotation * Vector3.Scale(size * 0.5f,
                    new Vector3((index & 1) == 0 ? -1 : 1, (index & 2) == 0 ? -1 : 1,
                        (index & 4) == 0 ? -1 : 1));
            }
            int[] faces = { 0, 4, 6, 2, 1, 3, 7, 5, 0, 1, 5, 4,
                2, 6, 7, 3, 0, 2, 3, 1, 4, 5, 7, 6 };
            for (int index = 0; index < faces.Length; index += 4)
            {
                Quad(corners[faces[index]], corners[faces[index + 1]],
                    corners[faces[index + 2]], corners[faces[index + 3]]);
            }
        }

        /// <summary>
        /// 換気管や排水口の円筒を追加します。
        /// </summary>
        internal void Cylinder(Vector3 center, float radius, float height, int segments = 12)
        {
            Vector3 bottom = center - Vector3.up * (height * 0.5f);
            Vector3 top = center + Vector3.up * (height * 0.5f);
            for (int segment = 0; segment < segments; segment++)
            {
                float start = Mathf.PI * 2 * segment / segments;
                float end = Mathf.PI * 2 * (segment + 1) / segments;
                Vector3 a = new Vector3(Mathf.Cos(start), 0, Mathf.Sin(start)) * radius;
                Vector3 b = new Vector3(Mathf.Cos(end), 0, Mathf.Sin(end)) * radius;
                Quad(bottom + a, top + a, top + b, bottom + b);
                Triangle(top, top + b, top + a);
                Triangle(bottom, bottom + a, bottom + b);
            }
        }

        /// <summary>
        /// 輪郭に沿って、高さ関数で定めた屋根または外壁を作成します。
        /// </summary>
        internal void Extrude(Vector2[] polygon, Func<float, float> top, Func<float, float> bottom,
            float minX, float maxX, int slices)
        {
            List<int> triangles = Triangulate(polygon);
            for (int slice = 0; slice < slices; slice++)
            {
                float left = Mathf.Lerp(minX, maxX, (float)slice / slices);
                float right = Mathf.Lerp(minX, maxX, (float)(slice + 1) / slices);
                for (int index = 0; index < triangles.Count; index += 3)
                {
                    var part = new List<Vector2>
                    {
                        polygon[triangles[index]], polygon[triangles[index + 1]], polygon[triangles[index + 2]]
                    };
                    part = Clip(Clip(part, left, true), right, false);
                    for (int vertex = 1; vertex < part.Count - 1; vertex++)
                    {
                        Triangle(Point(part[0], top), Point(part[vertex + 1], top), Point(part[vertex], top));
                        Triangle(Point(part[0], bottom), Point(part[vertex], bottom), Point(part[vertex + 1], bottom));
                    }
                }
            }
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                var cuts = new List<float> { 0, 1 };
                if (Mathf.Abs(b.x - a.x) > 0.0001f)
                {
                    for (int slice = 1; slice < slices; slice++)
                    {
                        float fraction = (Mathf.Lerp(minX, maxX, (float)slice / slices) - a.x) / (b.x - a.x);
                        if (fraction > 0 && fraction < 1)
                        {
                            cuts.Add(fraction);
                        }
                    }
                }
                cuts.Sort();
                for (int cut = 0; cut < cuts.Count - 1; cut++)
                {
                    Vector2 start = Vector2.Lerp(a, b, cuts[cut]);
                    Vector2 end = Vector2.Lerp(a, b, cuts[cut + 1]);
                    Quad(Point(start, bottom), Point(start, top), Point(end, top), Point(end, bottom));
                }
            }
        }

        /// <summary>
        /// 構築した形状をUnityメッシュへ変換します。
        /// </summary>
        internal Mesh Create(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_vertices);
            mesh.SetUVs(0, _uv);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 輪郭が単純多角形であることを確認し、反時計回りへ統一します。
        /// </summary>
        internal static Vector2[] Normalize(Vector2[] points)
        {
            if (points == null || points.Length < 3)
            {
                throw new ArgumentException("輪郭には3点以上が必要です。");
            }
            Vector2[] polygon = (Vector2[])points.Clone();
            float area = 0;
            for (int index = 0; index < polygon.Length; index++)
            {
                Vector2 a = polygon[index];
                Vector2 b = polygon[(index + 1) % polygon.Length];
                if (!float.IsFinite(a.x) || !float.IsFinite(a.y) || Vector2.Distance(a, b) < 0.001f)
                {
                    throw new ArgumentException("輪郭に不正な値または重複点があります。");
                }
                area += Cross(a, b);
                for (int other = index + 2; other < polygon.Length; other++)
                {
                    if ((other + 1) % polygon.Length == index)
                    {
                        continue;
                    }
                    Vector2 c = polygon[other];
                    Vector2 d = polygon[(other + 1) % polygon.Length];
                    if (Cross(b - a, c - a) * Cross(b - a, d - a) <= 0 &&
                        Cross(d - c, a - c) * Cross(d - c, b - c) <= 0 &&
                        Mathf.Max(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) <= Mathf.Min(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) &&
                        Mathf.Max(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) <= Mathf.Min(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y)))
                    {
                        throw new ArgumentException("自己交差する輪郭は生成できません。");
                    }
                }
            }
            if (Mathf.Abs(area) < 0.001f)
            {
                throw new ArgumentException("輪郭の面積が不足しています。");
            }
            if (area < 0)
            {
                Array.Reverse(polygon);
            }
            return polygon;
        }

        /// <summary>
        /// 各辺を外向きへ平行移動し、その交点から軒先の輪郭を構築します。
        /// </summary>
        /// <remarks>
        /// 凹形の内角を保持します。張り出しで輪郭が自己交差する場合や
        /// 鋭角の軒先が過度に長くなる場合は生成を中断します。
        /// </remarks>
        internal static Vector2[] ExpandFootprint(Vector2[] polygon, float distance)
        {
            if (!float.IsFinite(distance) || distance < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(distance));
            }
            if (distance == 0)
            {
                return (Vector2[])polygon.Clone();
            }
            var expanded = new Vector2[polygon.Length];
            for (int index = 0; index < polygon.Length; index++)
            {
                Vector2 incoming = (polygon[index] - polygon[(index + polygon.Length - 1) % polygon.Length]).normalized;
                Vector2 outgoing = (polygon[(index + 1) % polygon.Length] - polygon[index]).normalized;
                Vector2 normal = new Vector2(incoming.y, -incoming.x);
                Vector2 bisector = normal + new Vector2(outgoing.y, -outgoing.x);
                float denominator = Vector2.Dot(bisector, normal);
                if (denominator < 0.0001f)
                {
                    throw new ArgumentException("屋根の軒先を生成できない鋭角があります。");
                }
                Vector2 displacement = bisector * (distance / denominator);
                if (displacement.magnitude > distance * 4)
                {
                    throw new ArgumentException("軒先が長くなりすぎるため、輪郭の鋭角を緩めてください。");
                }
                expanded[index] = polygon[index] + displacement;
            }
            return Normalize(expanded);
        }

        /// <summary>
        /// 凹部を埋めず、耳切り法で多角形を三角形へ分割します。
        /// </summary>
        internal static List<int> Triangulate(Vector2[] polygon)
        {
            var remaining = new List<int>();
            var result = new List<int>();
            for (int index = 0; index < polygon.Length; index++)
            {
                remaining.Add(index);
            }
            while (remaining.Count > 3)
            {
                bool found = false;
                for (int index = 0; index < remaining.Count; index++)
                {
                    int a = remaining[(index + remaining.Count - 1) % remaining.Count];
                    int b = remaining[index];
                    int c = remaining[(index + 1) % remaining.Count];
                    if (Cross(polygon[b] - polygon[a], polygon[c] - polygon[b]) <= 0.000001f)
                    {
                        continue;
                    }
                    bool occupied = false;
                    foreach (int point in remaining)
                    {
                        if (point != a && point != b && point != c &&
                            Cross(polygon[b] - polygon[a], polygon[point] - polygon[a]) >= -0.000001f &&
                            Cross(polygon[c] - polygon[b], polygon[point] - polygon[b]) >= -0.000001f &&
                            Cross(polygon[a] - polygon[c], polygon[point] - polygon[c]) >= -0.000001f)
                        {
                            occupied = true;
                            break;
                        }
                    }
                    if (occupied)
                    {
                        continue;
                    }
                    result.AddRange(new[] { a, b, c });
                    remaining.RemoveAt(index);
                    found = true;
                    break;
                }
                if (!found)
                {
                    throw new ArgumentException("輪郭を分割できません。一直線上の余分な頂点を削除してください。");
                }
            }
            result.AddRange(remaining);
            return result;
        }

        /// <summary>
        /// 指定X座標で多角形を切り取ります。
        /// </summary>
        private static List<Vector2> Clip(List<Vector2> source, float boundary, bool keepRight)
        {
            var result = new List<Vector2>();
            for (int index = 0; index < source.Count; index++)
            {
                Vector2 a = source[index];
                Vector2 b = source[(index + 1) % source.Count];
                bool insideA = keepRight ? a.x >= boundary : a.x <= boundary;
                bool insideB = keepRight ? b.x >= boundary : b.x <= boundary;
                if (insideA)
                {
                    result.Add(a);
                }
                if (insideA != insideB)
                {
                    result.Add(Vector2.Lerp(a, b, (boundary - a.x) / (b.x - a.x)));
                }
            }
            return result;
        }

        /// <summary>
        /// 平面座標を指定した高さへ持ち上げます。
        /// </summary>
        private static Vector3 Point(Vector2 point, Func<float, float> height)
        {
            return new Vector3(point.x, height(point.x), point.y);
        }

        /// <summary>
        /// 平面ベクトルの外積を計算します。
        /// </summary>
        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }
    }
}
