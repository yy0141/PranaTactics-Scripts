using System;
using System.Collections.Generic;

using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 対戦シーンの盤面と地形を読み取り、独立した物理シーンへ検証用コライダーを複製します。
    /// </summary>
    internal sealed class MicroBattleMapFixture : IDisposable
    {
        /// <summary>
        /// 検証が所有する物理シーンです。
        /// </summary>
        private Scene _scene;

        /// <summary>
        /// 対戦シーンのJSONから取得した、実際に生成されるマスです。
        /// </summary>
        private readonly Dictionary<Vector2Int, (Vector3 Position, int Floor)> _cells = new();

        /// <summary>
        /// 対戦シーンのBoardManagerから取得した隣接座標です。
        /// </summary>
        private readonly Dictionary<Vector2Int, List<Vector2Int>> _neighbors = new();

        /// <summary>
        /// プレビューシーンを閉じた後も保持する検証用メッシュです。
        /// </summary>
        private readonly List<Mesh> _meshes = new();

        public IReadOnlyDictionary<Vector2Int, (Vector3 Position, int Floor)> Cells => _cells;
        public Transform Probe { get; private set; }
        public string Description { get; private set; }

        /// <summary>
        /// 編集中のシーンを閉じず、実戦用シーンの盤面データと地形だけを準備します。
        /// </summary>
        public MicroBattleMapFixture(string scenePath, int terrainLayers, FieldDefinition fieldOverride = null)
        {
            Scene source = default;
            try
            {
                source = EditorSceneManager.OpenPreviewScene(scenePath);
                BoardManager board = null;
                foreach (GameObject root in source.GetRootGameObjects())
                {
                    BoardManager candidate = root.GetComponentInChildren<BoardManager>(true);
                    if (candidate != null)
                    {
                        if (board != null)
                        {
                            throw new InvalidOperationException("対戦シーンにBoardManagerが複数あります。");
                        }
                        board = candidate;
                    }
                }
                if (board == null)
                {
                    throw new InvalidOperationException("選択した対戦シーンにBoardManagerがありません。");
                }
                var serialized = new SerializedObject(board);
                FieldDefinition field = fieldOverride != null ? fieldOverride : board.Field;
                BoardData data = field != null
                    ? field.BoardData
                    : serialized.FindProperty("_boardDataAsset").objectReferenceValue as BoardData;
                if (data == null || data.BoardJson == null)
                {
                    throw new InvalidOperationException("対戦シーンにBoardDataと盤面JSONが必要です。");
                }
                CaptureCells(board, data);
                GameObject fieldTerrain = null;
                if (field != null)
                {
                    if (field.TerrainPrefab == null)
                    {
                        throw new InvalidOperationException("対戦フィールドに地形Prefabがありません。");
                    }
                    fieldTerrain = (GameObject)PrefabUtility.InstantiatePrefab(field.TerrainPrefab, source);
                    fieldTerrain.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                }
                _scene = EditorSceneManager.NewPreviewScene();
                if (!_scene.GetPhysicsScene().IsValid() || _scene.GetPhysicsScene() == Physics.defaultPhysicsScene)
                {
                    throw new InvalidOperationException("検証用の独立した物理シーンを作成できません。");
                }
                int count = 0;
                GameObject[] terrainRoots = fieldOverride != null ? new[] { fieldTerrain } : source.GetRootGameObjects();
                foreach (GameObject root in terrainRoots)
                {
                    foreach (Collider collider in root.GetComponentsInChildren<Collider>())
                    {
                        if (collider.enabled && collider.gameObject.activeInHierarchy &&
                            (terrainLayers & (1 << collider.gameObject.layer)) != 0)
                        {
                            CloneCollider(collider);
                            count++;
                        }
                    }
                }
                if (count == 0)
                {
                    throw new InvalidOperationException("対戦シーンに検証対象レイヤーの地形コライダーがありません。");
                }
                var probe = new GameObject("Micro movement validation probe");
                SceneManager.MoveGameObjectToScene(probe, _scene);
                Probe = probe.transform;
                Physics.SyncTransforms();
                Description = $"{scenePath}, BoardData={data.name}, マス数={_cells.Count}, 地形Collider={count}, 独立Physics={_scene.GetPhysicsScene() != Physics.defaultPhysicsScene}";
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                if (source.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(source);
                }
            }
        }

        /// <summary>
        /// 実際のボード生成と同じ寸法・1始まり座標・Prefabの有無を使用します。
        /// </summary>
        private void CaptureCells(BoardManager board, BoardData data)
        {
            JObject rows = JObject.Parse(data.BoardJson.text);
            for (int y = 1; y <= rows.Count; y++)
            {
                JArray row = rows[y.ToString()] as JArray;
                if (row == null)
                {
                    throw new InvalidOperationException($"盤面JSONの行{y}がありません。");
                }
                for (int x = 1; x <= row.Count; x++)
                {
                    int floor = row[x - 1].Value<int>();
                    if (data.GetSpacePrefab(floor) == null)
                    {
                        continue;
                    }
                    Vector2Int coordinate = new Vector2Int(x, y);
                    Vector3 position = new Vector3(-BoardCellGeometry.GetHorizontalSpacing(data.Scale) * (x - 1),
                        0.0f, -BoardCellGeometry.GetVerticalSpacing(data.Scale) * (y - 1));
                    _cells.Add(coordinate, (position, floor));
                    _neighbors.Add(coordinate, board.GetAdjacentHexCellCoordinates(x, y));
                }
            }
        }

        /// <summary>
        /// 実戦の隣接判定で取得済みの6方向を返します。
        /// </summary>
        public IEnumerable<Vector2Int> GetNeighbors(Vector2Int coordinate)
        {
            return _neighbors[coordinate];
        }

        /// <summary>
        /// スクリプトや描画を複製せず、地形の形状と姿勢だけを独立シーンへ複製します。
        /// </summary>
        private void CloneCollider(Collider source)
        {
            var clone = new GameObject(source.name);
            SceneManager.MoveGameObjectToScene(clone, _scene);
            clone.layer = source.gameObject.layer;
            clone.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            clone.transform.localScale = source.transform.lossyScale;
            Collider target;
            if (source is MeshCollider mesh)
            {
                if (mesh.sharedMesh == null)
                {
                    throw new InvalidOperationException($"地形メッシュがありません: {source.name}");
                }
                var collider = clone.AddComponent<MeshCollider>();
                collider.cookingOptions = mesh.cookingOptions;
                Mesh copy = UnityEngine.Object.Instantiate(mesh.sharedMesh);
                _meshes.Add(copy);
                collider.sharedMesh = copy;
                collider.convex = mesh.convex;
                target = collider;
            }
            else if (source is BoxCollider box)
            {
                var collider = clone.AddComponent<BoxCollider>();
                collider.center = box.center;
                collider.size = box.size;
                target = collider;
            }
            else if (source is SphereCollider sphere)
            {
                var collider = clone.AddComponent<SphereCollider>();
                collider.center = sphere.center;
                collider.radius = sphere.radius;
                target = collider;
            }
            else if (source is CapsuleCollider capsule)
            {
                var collider = clone.AddComponent<CapsuleCollider>();
                collider.center = capsule.center;
                collider.radius = capsule.radius;
                collider.height = capsule.height;
                collider.direction = capsule.direction;
                target = collider;
            }
            else if (source is TerrainCollider terrain)
            {
                var collider = clone.AddComponent<TerrainCollider>();
                collider.terrainData = terrain.terrainData;
                target = collider;
            }
            else
            {
                throw new InvalidOperationException($"未対応の地形Collider: {source.GetType().Name}");
            }
            target.isTrigger = source.isTrigger;
        }

        /// <summary>
        /// 完了・中断・例外時に検証用シーンを閉じます。
        /// </summary>
        public void Dispose()
        {
            if (_scene.IsValid() && _scene.isLoaded)
            {
                EditorSceneManager.ClosePreviewScene(_scene);
            }
            _scene = default;
            foreach (Mesh mesh in _meshes)
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            _meshes.Clear();
        }
    }
}
