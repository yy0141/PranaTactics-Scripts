using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PranaTactics.Board
{
    /// <summary>
    /// 既存建物の上面を平面地図へ変換し、屋根輪郭と設備を生成します。
    /// </summary>
    public sealed class MacroMapGeometry
    {
        /// <summary>
        /// 地図の表示データです。
        /// </summary>
        private readonly MacroMapStyle _style;

        /// <summary>
        /// 屋根の頂点です。
        /// </summary>
        private readonly List<Vector3> _roofs = new();

        /// <summary>
        /// 輪郭線と設備の表示頂点です。
        /// </summary>
        private readonly List<Vector3> _lineVertices = new();

        /// <summary>
        /// 各線分の両端をShaderへ渡します。
        /// </summary>
        private readonly List<Vector4> _lineEndpoints = new();

        /// <summary>
        /// 線分の端と左右を識別する座標です。
        /// </summary>
        private readonly List<Vector2> _lineCorners = new();

        /// <summary>
        /// ワールド線幅と設備線の識別値です。
        /// </summary>
        private readonly List<Vector2> _lineWidths = new();

        /// <summary>
        /// 線分ごとの色です。
        /// </summary>
        private readonly List<Color> _lineColors = new();

        /// <summary>
        /// 線分の三角形インデックスです。
        /// </summary>
        private readonly List<int> _lineIndices = new();

        /// <summary>
        /// 高さ表示の単位となる個別の建物です。
        /// </summary>
        private readonly List<MacroBuildingFootprint> _buildings = new();

        public Mesh RoofMesh { get; private set; }
        public Mesh LineMesh { get; private set; }
        public IReadOnlyList<MacroBuildingFootprint> Buildings => _buildings.AsReadOnly();

        /// <summary>
        /// 地図表示データを受け取ります。
        /// </summary>
        public MacroMapGeometry(MacroMapStyle style)
        {
            _style = style;
        }

        /// <summary>
        /// 元の建物から屋根面と輪郭線の描画メッシュを生成します。
        /// </summary>
        /// <param name="projectionOffset">
        /// 全体マップからマクロ盤面へのワールド座標の平行移動です。
        /// </param>
        public void Build(IReadOnlyDictionary<Vector2Int, HexCell> cells,
            Transform source, Vector3 projectionOffset)
        {
            if (source != null)
            {
                foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>())
                {
                    ProjectBuilding(filter, projectionOffset, cells);
                }
            }

            if (_roofs.Count == 0)
            {
                BuildFallbackRoofs(cells);
            }

            RoofMesh = CreateSurface("Macro Roofs", _roofs);
            LineMesh = new Mesh { name = "Macro Building Outlines", indexFormat = IndexFormat.UInt32 };
            LineMesh.SetVertices(_lineVertices);
            LineMesh.SetColors(_lineColors);
            LineMesh.SetUVs(0, _lineEndpoints);
            LineMesh.SetUVs(1, _lineCorners);
            LineMesh.SetUVs(2, _lineWidths);
            LineMesh.SetTriangles(_lineIndices, 0);
            LineMesh.RecalculateBounds();
        }

        /// <summary>
        /// 上向きの三角形だけを投影し、元メッシュの外周線を抽出します。
        /// </summary>
        private void ProjectBuilding(MeshFilter filter, Vector3 offset,
            IReadOnlyDictionary<Vector2Int, HexCell> cells, bool registerBuilding = true)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable || !filter.TryGetComponent(out MeshRenderer renderer) ||
                mesh.name.StartsWith("Road", System.StringComparison.OrdinalIgnoreCase) ||
                mesh.name.Equals("MapRoadMarkings", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Vector3[] vertices = mesh.vertices;
            Material[] materials = renderer.sharedMaterials;
            var edges = new Dictionary<(Vector3Int, Vector3Int), (Vector3 First, Vector3 Second, Vector3 Normal, int Count, bool Ridge)>();
            int roofStart = _roofs.Count;
            var roofBounds = new Bounds();
            bool hasRoof = false;
            bool hasSlopedFace = false;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                bool isRoad = submesh < materials.Length && materials[submesh] != null &&
                    materials[submesh].name.IndexOf("Road", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isRoad)
                {
                    continue;
                }

                int[] triangles = mesh.GetTriangles(submesh);
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    Vector3 localA = vertices[triangles[index]];
                    Vector3 localB = vertices[triangles[index + 1]];
                    Vector3 localC = vertices[triangles[index + 2]];
                    Vector3 normal = filter.transform.TransformDirection(Vector3.Cross(localB - localA, localC - localA)).normalized;
                    if (normal.y < 0.5f)
                    {
                        continue;
                    }

                    Vector3 first = Project(filter.transform, localA, offset, 0.04f);
                    Vector3 second = Project(filter.transform, localB, offset, 0.04f);
                    Vector3 third = Project(filter.transform, localC, offset, 0.04f);
                    if (Vector3.Cross(second - first, third - first).sqrMagnitude < 0.0001f)
                    {
                        continue;
                    }

                    _roofs.Add(first);
                    _roofs.Add(second);
                    _roofs.Add(third);
                    CountEdge(edges, first, second, normal);
                    CountEdge(edges, second, third, normal);
                    CountEdge(edges, third, first, normal);
                    hasSlopedFace |= normal.y < 0.995f;
                    if (!hasRoof)
                    {
                        roofBounds = new Bounds(first, Vector3.zero);
                        hasRoof = true;
                    }

                    roofBounds.Encapsulate(first);
                    roofBounds.Encapsulate(second);
                    roofBounds.Encapsulate(third);
                }
            }

            var boundary = new List<(Vector3, Vector3)>();
            foreach (var edge in edges.Values)
            {
                if (edge.Count == 1)
                {
                    AddLine(edge.First, edge.Second, _style.OutlineWidth, _style.OutlineColor);
                    boundary.Add((edge.First, edge.Second));
                }
                else if (edge.Count == 2 && edge.Ridge)
                {
                    AddLine(edge.First, edge.Second, _style.OutlineWidth * 0.75f, _style.DetailColor, true);
                }
            }

            if (hasRoof)
            {
                if (!hasSlopedFace)
                {
                    AddEquipment(roofBounds, roofStart);
                }
                if (registerBuilding)
                {
                    _buildings.Add(new MacroBuildingFootprint(filter.name,
                        _roofs.GetRange(roofStart, _roofs.Count - roofStart), boundary, cells));
                }
            }
        }

        /// <summary>
        /// 頂点を盤面に投影し、元の建物の高さがマクロの視認性へ影響しないようにします。
        /// </summary>
        private static Vector3 Project(Transform source, Vector3 vertex, Vector3 offset, float elevation)
        {
            Vector3 position = source.TransformPoint(vertex) + offset;
            position.y = elevation;
            return position;
        }

        /// <summary>
        /// 重複した辺を統合し、外周と屋根面の向きが変わる稜線を判別します。
        /// </summary>
        private static void CountEdge(
            Dictionary<(Vector3Int, Vector3Int), (Vector3 First, Vector3 Second, Vector3 Normal, int Count, bool Ridge)> edges,
            Vector3 first, Vector3 second, Vector3 normal)
        {
            Vector3Int firstKey = Vector3Int.RoundToInt(first * 1000.0f);
            Vector3Int secondKey = Vector3Int.RoundToInt(second * 1000.0f);
            bool reverse = firstKey.x > secondKey.x ||
                (firstKey.x == secondKey.x && firstKey.z > secondKey.z);
            var key = reverse ? (secondKey, firstKey) : (firstKey, secondKey);
            if (edges.TryGetValue(key, out var edge))
            {
                float alignment = Vector3.Dot(edge.Normal, normal);
                float horizontalAlignment = alignment - edge.Normal.y * normal.y;
                bool ridge = alignment < 0.96f || horizontalAlignment < -0.0001f;
                edges[key] = (edge.First, edge.Second, edge.Normal, edge.Count + 1, edge.Ridge || ridge);
            }
            else
            {
                edges.Add(key, (first, second, normal, 1, false));
            }
        }

        /// <summary>
        /// 建物の上面を参照できないシーンでも床データに一致する屋根を生成します。
        /// </summary>
        private void BuildFallbackRoofs(IReadOnlyDictionary<Vector2Int, HexCell> cells)
        {
            foreach (IReadOnlyList<Vector2Int> region in MacroRoofRegions.Find(cells))
            {
                int start = _roofs.Count;
                foreach (Vector2Int coordinate in region)
                {
                    MeshFilter filter = cells[coordinate].GetComponent<MeshFilter>();
                    ProjectBuilding(filter, Vector3.zero, cells, false);
                }

                if (_roofs.Count > start)
                {
                    _buildings.Add(new MacroBuildingFootprint("Fallback Roof",
                        _roofs.GetRange(start, _roofs.Count - start), new List<(Vector3, Vector3)>(), cells));
                }
            }
        }

        /// <summary>
        /// 大きい屋根へ控えめな通気設備を配置します。
        /// </summary>
        private void AddEquipment(Bounds bounds, int roofStart)
        {
            if (bounds.size.x < 12.0f || bounds.size.z < 12.0f)
            {
                return;
            }

            Vector3 center = new Vector3(bounds.min.x + 3.0f, 0.08f, bounds.max.z - 3.0f);
            Vector3 right = Vector3.right * 1.25f;
            Vector3 forward = Vector3.forward * 1.0f;
            if (!IsOnRoof(center - right - forward, roofStart) ||
                !IsOnRoof(center + right - forward, roofStart) ||
                !IsOnRoof(center + right + forward, roofStart) ||
                !IsOnRoof(center - right + forward, roofStart))
            {
                return;
            }

            AddLine(center - right - forward, center + right - forward, 0.2f, _style.DetailColor, true);
            AddLine(center + right - forward, center + right + forward, 0.2f, _style.DetailColor, true);
            AddLine(center + right + forward, center - right + forward, 0.2f, _style.DetailColor, true);
            AddLine(center - right + forward, center - right - forward, 0.2f, _style.DetailColor, true);
        }

        /// <summary>
        /// 屋根より上へ、画面上の線幅補正と丸い端の描画に必要な線分データを追加します。
        /// </summary>
        private void AddLine(Vector3 first, Vector3 second, float width, Color color, bool isDetail = false)
        {
            first.y = 0.08f;
            second.y = 0.08f;
            Vector3 direction = second - first;
            if (direction.sqrMagnitude < 0.000001f)
            {
                return;
            }

            Vector3 side = Vector3.Cross(Vector3.up, direction.normalized) * width * 0.5f;
            Color vertexColor = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            int start = _lineVertices.Count;
            _lineVertices.Add(first - side);
            _lineVertices.Add(first + side);
            _lineVertices.Add(second + side);
            _lineVertices.Add(second - side);
            _lineCorners.Add(new Vector2(0.0f, -1.0f));
            _lineCorners.Add(new Vector2(0.0f, 1.0f));
            _lineCorners.Add(new Vector2(1.0f, 1.0f));
            _lineCorners.Add(new Vector2(1.0f, -1.0f));
            for (int index = 0; index < 4; index++)
            {
                _lineEndpoints.Add(new Vector4(first.x, first.z, second.x, second.z));
                _lineWidths.Add(new Vector2(width, isDetail ? 1.0f : 0.0f));
                _lineColors.Add(vertexColor);
            }

            _lineIndices.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        /// <summary>
        /// 設備が対象建物の上面に含まれ、凹型建物の外へ出ないことを確認します。
        /// </summary>
        private bool IsOnRoof(Vector3 point, int start)
        {
            for (int index = start; index < _roofs.Count; index += 3)
            {
                Vector3 first = _roofs[index];
                Vector3 second = _roofs[index + 1];
                Vector3 third = _roofs[index + 2];
                float sideA = Vector3.Cross(second - first, point - first).y;
                float sideB = Vector3.Cross(third - second, point - second).y;
                float sideC = Vector3.Cross(first - third, point - third).y;
                if ((sideA >= 0 && sideB >= 0 && sideC >= 0) ||
                    (sideA <= 0 && sideB <= 0 && sideC <= 0))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 三角形リストから所有権を呼び出し元へ渡すメッシュを構築します。
        /// </summary>
        private static Mesh CreateSurface(string name, List<Vector3> vertices)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            var indices = new int[vertices.Count];
            for (int index = 0; index < indices.Length; index++)
            {
                indices[index] = index;
            }

            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
