#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Board;
using PranaTactics.Pranam;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 撮影用の配置、登坂する建物、加速コースとアルクス用の壁を管理します。
    /// </summary>
    internal sealed class PranamCaptureStage : IDisposable
    {
        /// <summary>
        /// 撮影用のボードです。
        /// </summary>
        private readonly BoardManager _board;

        /// <summary>
        /// 壁の描画と当たり判定を保持するオブジェクトです。
        /// </summary>
        private GameObject _wall;

        /// <summary>
        /// 透明度を変更する撮影専用のマテリアルです。
        /// </summary>
        private Material _wallMaterial;
        private Color _wallColor;

        /// <summary>
        /// 平地走行の目印と、その専用マテリアルです。
        /// </summary>
        private GameObject _movementMarkers;
        private Material _movementMarkerMaterial;

        /// <summary>
        /// 建物付きボードに対応する、実際の登坂用のWall地形です。
        /// </summary>
        private GameObject _buildings;

        /// <summary>
        /// 共通マップ処理へ渡す、コライダーを持たない投影元です。
        /// </summary>
        private GameObject _mapSource;

        /// <summary>
        /// ワールド寸法に合わせたUVを持つ撮影用メッシュです。
        /// </summary>
        private readonly List<Mesh> _buildingMeshes = new();

        public Vector2Int AttackerCell => new Vector2Int(19, 60);
        public Vector2Int TrapCell => new Vector2Int(19, 42);

        /// <summary>
        /// 敵の進入路を塞がず、罠の外から観察できるマスを取得します。
        /// </summary>
        public Vector2Int GetTrapObserverCell(TrapperPranamData trap)
        {
            Vector2Int cell = new Vector2Int(TrapCell.x - (trap.TriggerRange + 1) * 2, TrapCell.y + 2);
            if (_board.GetMicroPhaseHexCell(cell.x, cell.y) == null)
            {
                throw new InvalidOperationException("罠の検知範囲が広すぎて、観察用のマスを配置できません。");
            }

            return cell;
        }

        /// <summary>
        /// 撮影に使用するボードを受け取ります。
        /// </summary>
        public PranamCaptureStage(BoardManager board)
        {
            _board = board ?? throw new ArgumentNullException(nameof(board));
        }

        /// <summary>
        /// 検知範囲の外から始め、ファレとアキエスは設置マスで経路を終えます。
        /// </summary>
        public List<Vector2Int> CreateTrapPath(TrapperPranamData trap)
        {
            List<Vector2Int> path = PranamCapturePath.Create(TrapCell, trap.TriggerRange,
                trap is ExplosiveTrapperPranamData || trap is StealthBreakTrapperPranamData);
            foreach (Vector2Int cell in path)
            {
                if (_board.GetMicroPhaseHexCell(cell.x, cell.y) == null)
                {
                    throw new InvalidOperationException("罠の進入経路が撮影フィールドを超えています。");
                }
            }

            return path;
        }

        /// <summary>
        /// 罠の進入開始位置、デコイの観察位置、または実際の射程内のマスを選びます。
        /// </summary>
        public Vector2Int FindTargetCell(PranamData weapon, float range, float ratio)
        {
            if (weapon is TrapperPranamData trap)
            {
                return CreateTrapPath(trap)[0];
            }

            if (weapon is HopperPranamData || weapon is AcceleratePranamData)
            {
                return new Vector2Int(25, 56);
            }

            if (weapon is DecoyPranamData)
            {
                if (_board.GetMicroPhaseHexCell(TrapCell.x, TrapCell.y) == null)
                {
                    throw new InvalidOperationException("射程のない兵装を観察する敵の配置先がありません。");
                }

                return TrapCell;
            }

            if (weapon is EnhancedRadarPranamData radar)
            {
                range = radar.Radius;
            }

            Vector3 origin = _board.GetMicroPhaseHexCellPosition(AttackerCell.x, AttackerCell.y);
            float desired = range * Mathf.Clamp(ratio, 0.1f, 0.95f);
            float best = float.MaxValue;
            Vector2Int result = default;
            for (int y = AttackerCell.y - 1; y >= 1; y--)
            {
                for (int x = 1; x <= 36; x++)
                {
                    Vector2Int cell = new Vector2Int(x, y);
                    if (_board.GetMicroPhaseHexCell(cell.x, cell.y) == null)
                    {
                        continue;
                    }

                    float distance = Vector3.Distance(origin, _board.GetMicroPhaseHexCellPosition(cell.x, cell.y));
                    float score = Mathf.Abs(distance - desired) + Mathf.Abs(x - AttackerCell.x) * 0.01f;
                    if (distance <= range && score < best)
                    {
                        best = score;
                        result = cell;
                    }
                }
            }

            if (best == float.MaxValue)
            {
                throw new InvalidOperationException("射程内に敵を配置できません。兵装の範囲設定を確認してください。");
            }

            return result;
        }

        /// <summary>
        /// 円移動から手動操作へ移る際の盤面座標を実位置に揃えます。
        /// </summary>
        public Vector2Int FindNearestCell(Vector3 position)
        {
            float best = float.MaxValue;
            Vector2Int result = AttackerCell;
            for (int y = 1; y <= 72; y++)
            {
                for (int x = 1; x <= 36; x++)
                {
                    if (_board.GetMicroPhaseHexCell(x, y) == null)
                    {
                        continue;
                    }
                    float distance = (_board.GetMicroPhaseHexCellPosition(x, y) - position).sqrMagnitude;
                    if (distance < best)
                    {
                        best = distance;
                        result = new Vector2Int(x, y);
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 当たり判定を変えずに描画だけを透過できる壁を両者の中間へ置きます。
        /// </summary>
        public void CreateWall(Vector3 first, Vector3 second, Material source, GameObject fieldPrefab, Transform parent)
        {
            ClearWall();
            if (source == null)
            {
                throw new InvalidOperationException("撮影用の壁マテリアルがありません。");
            }

            MeshRenderer fieldRenderer = fieldPrefab != null ? fieldPrefab.GetComponentInChildren<MeshRenderer>(true) : null;
            if (fieldRenderer == null || fieldRenderer.sharedMaterial == null)
            {
                throw new InvalidOperationException("撮影フィールドのPrefabに壁へ使用できる描画がありません。");
            }

            _wall = UnityEngine.Object.Instantiate(fieldRenderer.gameObject, parent);
            _wall.name = "Arcus Capture Wall";
            _wall.transform.SetParent(parent);
            _wall.transform.position = (first + second) * 0.5f + Vector3.up * 6.0f;
            _wall.transform.rotation = Quaternion.LookRotation(second - first);
            _wall.transform.localScale = new Vector3(35.0f, 24.0f, 1.0f);
            int wallLayer = LayerMask.NameToLayer("Wall");
            if (wallLayer < 0)
            {
                throw new InvalidOperationException("Wallレイヤーがありません。");
            }

            _wall.layer = wallLayer;
            Material fieldMaterial = fieldRenderer.sharedMaterial;
            _wallMaterial = new Material(fieldMaterial);
            _wallColor = fieldMaterial.HasProperty("_BaseColor") ? fieldMaterial.GetColor("_BaseColor") : Color.white;
            if (_wallMaterial.HasProperty("_Surface"))
            {
                _wallMaterial.SetFloat("_Surface", 1.0f);
                _wallMaterial.SetFloat("_Blend", 0.0f);
                _wallMaterial.SetFloat("_BlendModePreserveSpecular", 0.0f);
                _wallMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                _wallMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                _wallMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                _wallMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                _wallMaterial.SetFloat("_ZWrite", 0.0f);
                _wallMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _wallMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                _wallMaterial.DisableKeyword("_ALPHAMODULATE_ON");
                _wallMaterial.SetOverrideTag("RenderType", "Transparent");
                _wallMaterial.renderQueue = (int)RenderQueue.Transparent;
                _wallMaterial.SetShaderPassEnabled("ShadowCaster", false);
            }
            else
            {
                _wallMaterial.shader = source.shader;
                _wallMaterial.SetFloat("_Alpha", 1.0f);
                _wallMaterial.SetColor("_Color", _wallColor);
            }
            if (fieldMaterial.HasProperty("_BaseMap"))
            {
                _wallMaterial.SetTexture("_BaseMap", fieldMaterial.GetTexture("_BaseMap"));
                Vector2 tiling = fieldMaterial.GetTextureScale("_BaseMap");
                Vector3 scale = fieldRenderer.transform.localScale;
                _wallMaterial.SetTextureScale("_BaseMap", new Vector2(
                    tiling.x * 35.0f / Mathf.Max(0.01f, scale.x),
                    tiling.y * 24.0f / Mathf.Max(0.01f, scale.z)));
            }
            _wall.GetComponent<Renderer>().sharedMaterial = _wallMaterial;
        }

        /// <summary>
        /// 視点と発射状態に応じた壁の透明度を設定します。
        /// </summary>
        public void ShowWall(bool isTransparent)
        {
            if (_wallMaterial != null)
            {
                float alpha = isTransparent ? 0.2f : 1.0f;
                if (_wallMaterial.HasProperty("_Alpha"))
                {
                    _wallMaterial.SetFloat("_Alpha", alpha);
                }
                else
                {
                    Color color = _wallColor;
                    color.a *= alpha;
                    _wallMaterial.SetColor("_BaseColor", color);
                }
            }
        }

        /// <summary>
        /// 開始位置と各区間の目印を、衝突判定を持たない地面の帯として配置します。
        /// </summary>
        public void CreateMovementMarkers(Material source, Transform parent)
        {
            if (source == null)
            {
                throw new InvalidOperationException("加速コースの目印に使用するマテリアルがありません。");
            }
            _movementMarkers = new GameObject("Acceleration Course Markers");
            _movementMarkers.transform.SetParent(parent, false);
            _movementMarkerMaterial = new Material(source);
            _movementMarkerMaterial.SetColor("_Color", new Color(0.2f, 0.8f, 0.9f, 1.0f));
            _movementMarkerMaterial.SetFloat("_Alpha", 1.0f);
            List<Vector2Int> points = PranamCapturePath.CreateAccelerationCourse(AttackerCell);
            points.Insert(0, AttackerCell);
            foreach (Vector2Int cell in points)
            {
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
                marker.name = "Course " + cell.y;
                marker.transform.SetParent(_movementMarkers.transform, false);
                marker.transform.position = _board.GetMicroPhaseHexCellPosition(cell.x, cell.y) +
                    Vector3.up * (_board.GetMicroPhaseHexCellScale(cell.x, cell.y).y * 0.5f + 0.04f);
                marker.transform.localScale = new Vector3(12.0f, 0.02f, 0.35f);
                marker.layer = 2;
                marker.GetComponent<Collider>().enabled = false;
                marker.GetComponent<Renderer>().sharedMaterial = _movementMarkerMaterial;
            }
        }

        /// <summary>
        /// 経路判定の段数だけでなく、ミクロの地形検査へ渡す実体の建物を生成します。
        /// </summary>
        public void CreateHopperBuildings(GameObject fieldPrefab, Material buildingMaterial, Transform parent)
        {
            MeshRenderer source = fieldPrefab != null ? fieldPrefab.GetComponentInChildren<MeshRenderer>(true) : null;
            int layer = LayerMask.NameToLayer("Wall");
            if (source == null || buildingMaterial == null || source.GetComponent<BoxCollider>() == null || layer < 0)
            {
                throw new InvalidOperationException("ホッパーの撮影にはWall用のボックス地形とマテリアルが必要です。");
            }
            _buildings = new GameObject("Hopper Capture Buildings");
            _buildings.transform.SetParent(parent, false);
            CreateBuilding(source, buildingMaterial, layer, 16, 22, 3);
            CreateBuilding(source, buildingMaterial, layer, 10, 15, 4);
        }

        /// <summary>
        /// マスの中心間の中点を境界とし、屋上を対応する段数の高さへ合わせます。
        /// </summary>
        private void CreateBuilding(MeshRenderer source, Material material, int layer, int firstColumn, int lastColumn, int floor)
        {
            Vector3 minimum = new Vector3(float.MaxValue, 0.0f, float.MaxValue);
            Vector3 maximum = new Vector3(float.MinValue, 0.0f, float.MinValue);
            float roof = 0.0f;
            for (int y = 50; y <= 58; y++)
            {
                for (int x = firstColumn; x <= lastColumn; x++)
                {
                    HexCell cell = _board.GetMicroPhaseHexCell(x, y);
                    if (cell == null || cell.GetFloor() != floor)
                    {
                        continue;
                    }
                    Vector3 position = cell.transform.position;
                    minimum.x = Mathf.Min(minimum.x, position.x);
                    minimum.z = Mathf.Min(minimum.z, position.z);
                    maximum.x = Mathf.Max(maximum.x, position.x);
                    maximum.z = Mathf.Max(maximum.z, position.z);
                    roof = cell.transform.localScale.y * 0.5f;
                }
            }
            if (roof <= 0.0f)
            {
                throw new InvalidOperationException("ホッパー撮影用の建物とマスの段数が一致しません。");
            }
            Vector3 origin = _board.GetMicroPhaseHexCellPosition(AttackerCell.x, AttackerCell.y);
            float halfWidth = Mathf.Abs(_board.GetMicroPhaseHexCellPosition(17, 60).x - origin.x) * 0.25f;
            float halfDepth = Mathf.Abs(_board.GetMicroPhaseHexCellPosition(19, 58).z - origin.z) * 0.25f;
            GameObject building = UnityEngine.Object.Instantiate(source.gameObject, _buildings.transform);
            building.name = "Hopper Building Floor " + floor;
            building.layer = layer;
            building.transform.SetPositionAndRotation(new Vector3(
                (minimum.x + maximum.x) * 0.5f, roof * 0.5f, (minimum.z + maximum.z) * 0.5f), Quaternion.identity);
            building.transform.localScale = new Vector3(
                maximum.x - minimum.x + halfWidth * 2.0f, roof, maximum.z - minimum.z + halfDepth * 2.0f);
            building.GetComponent<Renderer>().sharedMaterial = material;
            ConfigureBuildingMesh(building);
            building.GetComponent<BoxCollider>().isTrigger = false;
        }

        /// <summary>
        /// 通常ゲームの建物と同様に面の寸法からUVを設定し、拡大した箱で模様を引き伸ばしません。
        /// </summary>
        private void ConfigureBuildingMesh(GameObject building)
        {
            MeshFilter filter = building.GetComponent<MeshFilter>();
            Mesh mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
            mesh.name = building.name + " Mesh";
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            var coordinates = new Vector2[vertices.Length];
            Vector3 size = building.transform.localScale;
            for (int index = 0; index < vertices.Length; index++)
            {
                Vector3 point = Vector3.Scale(vertices[index], size);
                coordinates[index] = Mathf.Abs(normals[index].y) > 0.5f
                    ? new Vector2(point.x, point.z)
                    : Mathf.Abs(normals[index].x) > 0.5f
                        ? new Vector2(point.z, point.y) : new Vector2(point.x, point.y);
            }
            mesh.uv = coordinates;
            mesh.RecalculateTangents();
            filter.sharedMesh = mesh;
            _buildingMeshes.Add(mesh);
        }

        /// <summary>
        /// 平地を盤面の全域へ合わせ、通常の道路マテリアルと当たり判定を維持します。
        /// </summary>
        public void ConfigureField(MeshRenderer field)
        {
            if (field == null || field.sharedMaterial == null)
            {
                throw new InvalidOperationException("撮影シーンの地面が設定されていません。");
            }
            Bounds bounds = default;
            bool found = false;
            for (int y = 1; y <= 72; y++)
            {
                for (int x = 1; x <= 36; x++)
                {
                    HexCell cell = _board.GetMicroPhaseHexCell(x, y);
                    if (cell == null || !cell.TryGetComponent(out MeshRenderer renderer))
                    {
                        continue;
                    }
                    if (!found)
                    {
                        bounds = renderer.bounds;
                        found = true;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }
            }
            if (!found)
            {
                throw new InvalidOperationException("撮影フィールドに有効なマスがありません。");
            }
            field.transform.SetPositionAndRotation(new Vector3(bounds.center.x, 0.0f, bounds.center.z), Quaternion.identity);
            field.transform.localScale = new Vector3(bounds.size.x, field.transform.localScale.y, bounds.size.z);
        }

        /// <summary>
        /// 実際の地面と建物の輪郭を、通常ゲームの地図マテリアル・輪郭線・屋上設備へ変換します。
        /// </summary>
        public void RefreshPresentation(MeshRenderer field, Transform parent)
        {
            _mapSource = new GameObject("Capture Map Source");
            _mapSource.transform.SetParent(parent, false);
            Vector3 mapOffset = _board.GetMapHexCellPosition(AttackerCell.x, AttackerCell.y) -
                _board.GetMicroPhaseHexCellPosition(AttackerCell.x, AttackerCell.y);
            AddMapSource(field, mapOffset);
            if (_buildings != null)
            {
                foreach (MeshRenderer building in _buildings.GetComponentsInChildren<MeshRenderer>())
                {
                    AddMapSource(building, mapOffset);
                }
            }
            _board.RefreshPresentation(_mapSource.transform);
        }

        /// <summary>
        /// 投影に必要な描画情報だけを複製し、物理判定や編集用コンポーネントを地図へ持ち込みません。
        /// </summary>
        private void AddMapSource(MeshRenderer source, Vector3 offset)
        {
            var owner = new GameObject(source.name);
            owner.transform.SetParent(_mapSource.transform, false);
            owner.transform.SetPositionAndRotation(source.transform.position + offset, source.transform.rotation);
            owner.transform.localScale = source.transform.lossyScale;
            owner.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            owner.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
        }

        /// <summary>
        /// 前の試行の建物、コース、壁と専用マテリアルを破棄します。
        /// </summary>
        public void Dispose()
        {
            if (_mapSource != null)
            {
                UnityEngine.Object.Destroy(_mapSource);
            }
            _mapSource = null;
            foreach (Mesh mesh in _buildingMeshes)
            {
                UnityEngine.Object.Destroy(mesh);
            }
            _buildingMeshes.Clear();
            if (_buildings != null)
            {
                UnityEngine.Object.Destroy(_buildings);
            }
            _buildings = null;
            if (_movementMarkers != null)
            {
                UnityEngine.Object.Destroy(_movementMarkers);
            }
            if (_movementMarkerMaterial != null)
            {
                UnityEngine.Object.Destroy(_movementMarkerMaterial);
            }
            _movementMarkers = null;
            _movementMarkerMaterial = null;
            ClearWall();
        }

        /// <summary>
        /// 地図の投影元を維持したまま、半透明壁だけを作り直せるよう解放します。
        /// </summary>
        private void ClearWall()
        {
            if (_wall != null)
            {
                UnityEngine.Object.Destroy(_wall);
            }

            if (_wallMaterial != null)
            {
                UnityEngine.Object.Destroy(_wallMaterial);
            }

            _wall = null;
            _wallMaterial = null;
        }
    }
}
#endif
