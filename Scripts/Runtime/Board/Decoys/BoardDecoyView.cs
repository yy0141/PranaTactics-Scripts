using System;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Match.Phases;
using PranaTactics.UI.Gameplay;

namespace PranaTactics.Board
{
    /// <summary>
    /// 味方には方向付き三角形、敵には通常のUnitと同じ形と大きさのデコイを表示します。
    /// </summary>
    internal sealed class BoardDecoyView : IDisposable
    {
        /// <summary>
        /// 味方向けの生成元に対する表示サイズの倍率です。
        /// </summary>
        private const float k_DisplayScale = 1.5f;

        /// <summary>
        /// MapとMacroの独立した表示、およびその配色です。
        /// </summary>
        private readonly GameObject[] _roots = new GameObject[2];
        private readonly Renderer[] _bodies = new Renderer[2];
        private readonly Mesh[] _meshes = new Mesh[2];

        /// <summary>
        /// チーム切り替え時に表示メッシュを差し替えるコンポーネントです。
        /// </summary>
        private readonly MeshFilter[] _filters = new MeshFilter[2];

        /// <summary>
        /// 敵向けに使用する生成元の共有メッシュです。
        /// </summary>
        private readonly Mesh[] _unitMeshes = new Mesh[2];

        /// <summary>
        /// 敵向けに使用する生成元の表示スケールです。
        /// </summary>
        private readonly Vector3[] _unitScales = new Vector3[2];

        /// <summary>
        /// 味方向け三角形の表示スケールです。
        /// </summary>
        private readonly Vector3[] _triangleScales = new Vector3[2];

        /// <summary>
        /// 敵向けに使用する生成元の回転です。
        /// </summary>
        private readonly Quaternion[] _unitRotations = new Quaternion[2];

        /// <summary>
        /// 停止中も保持する味方向け三角形の回転です。
        /// </summary>
        private readonly Quaternion[] _triangleRotations = new Quaternion[2];
        private readonly MaterialPropertyBlock _properties = new();
        private readonly int _ownerTeam;

        /// <summary>
        /// カメラ、コライダー、兵装を持たないマップ専用モデルを作成します。
        /// </summary>
        public BoardDecoyView(GameObject mapModel, GameObject macroModel, int ownerTeam, Transform parent)
        {
            _ownerTeam = ownerTeam;
            CreateModel(0, mapModel, parent);
            CreateModel(1, macroModel, parent);
        }

        /// <summary>
        /// 生成元の表示情報を保持し、味方向けの輪郭線のない三角柱を作成します。
        /// </summary>
        private void CreateModel(int index, GameObject source, Transform parent)
        {
            MeshFilter mesh = source != null ? source.GetComponentInChildren<MeshFilter>(true) : null;
            Renderer renderer = mesh != null ? mesh.GetComponent<Renderer>() : null;
            if (mesh == null || mesh.sharedMesh == null || renderer == null || renderer.sharedMaterial == null)
            {
                Debug.LogError("デコイの生成元にマップ用のメッシュがありません。");
                return;
            }
            var root = new GameObject("Decoy Map Model");
            root.transform.SetParent(parent, false);
            Bounds bounds = mesh.sharedMesh.bounds;
            Vector3 sourceScale = mesh.transform.lossyScale;
            float length = Mathf.Max(
                bounds.size.x * Mathf.Abs(sourceScale.x),
                bounds.size.z * Mathf.Abs(sourceScale.z));
            _unitMeshes[index] = mesh.sharedMesh;
            _unitScales[index] = sourceScale;
            _unitRotations[index] = mesh.transform.rotation;
            _triangleScales[index] = new Vector3(length, Mathf.Abs(sourceScale.y), length) * k_DisplayScale;
            _triangleRotations[index] = Quaternion.Euler(0.0f, mesh.transform.eulerAngles.y, 0.0f);
            root.transform.localScale = _unitScales[index];
            root.transform.rotation = _unitRotations[index];
            root.layer = LayerMask.NameToLayer("Unit");
            _meshes[index] = CreateTriangleMesh(bounds.min.y, bounds.max.y);
            _filters[index] = root.AddComponent<MeshFilter>();
            _filters[index].sharedMesh = _unitMeshes[index];
            var body = root.AddComponent<MeshRenderer>();
            body.sharedMaterial = renderer.sharedMaterial;
            body.shadowCastingMode = ShadowCastingMode.Off;
            body.receiveShadows = false;
            _roots[index] = root;
            _bodies[index] = body;
            root.SetActive(false);
        }

        /// <summary>
        /// 上面が40度・70度・70度となり、ローカル前方に頂点を持つ三角柱を作成します。
        /// </summary>
        private static Mesh CreateTriangleMesh(float bottom, float top)
        {
            float halfWidth = Mathf.Tan(20.0f * Mathf.Deg2Rad);
            const float k_Tip = 2.0f / 3.0f;
            const float k_Back = -1.0f / 3.0f;
            var mesh = new Mesh
            {
                name = "Decoy Triangle 40-70-70",
                vertices = new[]
                {
                    new Vector3(0.0f, top, k_Tip),
                    new Vector3(halfWidth, top, k_Back),
                    new Vector3(-halfWidth, top, k_Back),
                    new Vector3(0.0f, bottom, k_Tip),
                    new Vector3(halfWidth, bottom, k_Back),
                    new Vector3(-halfWidth, bottom, k_Back)
                },
                triangles = new[]
                {
                    0, 1, 2,
                    3, 5, 4,
                    0, 3, 4, 0, 4, 1,
                    1, 4, 5, 1, 5, 2,
                    2, 5, 3, 2, 3, 0
                }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 観測チームに応じた形状と大きさ、通常のチームカラーと移動位置・方向を反映します。
        /// </summary>
        public void Refresh(BoardManager board, BoardDecoyState state, int observerTeam, bool visible)
        {
            Color color = GameplayColorSettings.GetTeamColor(_ownerTeam);
            BoardDecoyMessage data = state.Data;
            bool isAllied = observerTeam == _ownerTeam;
            bool isMicro = MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro;
            Vector2Int coordinate = state.Coordinate;
            for (int index = 0; index < _roots.Length; index++)
            {
                if (_roots[index] == null)
                {
                    continue;
                }
                _roots[index].SetActive(visible);
                if (!visible)
                {
                    continue;
                }
                Vector3 from = GetDisplayPosition(board, index, data.X, data.Y);
                Vector3 to = GetDisplayPosition(board, index, data.TargetX, data.TargetY);
                if (isMicro)
                {
                    Vector3 sourceOffset = data.From - board.GetMicroPhaseHexCellPosition(data.X, data.Y);
                    Vector3 targetOffset = data.To - board.GetMicroPhaseHexCellPosition(data.TargetX, data.TargetY);
                    from.x += sourceOffset.x;
                    from.z += sourceOffset.z;
                    to.x += targetOffset.x;
                    to.z += targetOffset.z;
                }
                else
                {
                    from = GetDisplayPosition(board, index, coordinate.x, coordinate.y);
                    to = from;
                }
                _roots[index].transform.position = Vector3.Lerp(from, to, state.Progress);
                Vector3 direction = to - from;
                direction.y = 0.0f;
                if (direction.sqrMagnitude > 0.000001f)
                {
                    _triangleRotations[index] = Quaternion.LookRotation(direction, Vector3.up);
                }
                Mesh displayMesh = isAllied ? _meshes[index] : _unitMeshes[index];
                if (_filters[index].sharedMesh != displayMesh)
                {
                    _filters[index].sharedMesh = displayMesh;
                }
                _roots[index].transform.localScale = isAllied ? _triangleScales[index] : _unitScales[index];
                _roots[index].transform.rotation = isAllied ? _triangleRotations[index] : _unitRotations[index];
                _properties.SetColor("_BaseColor", color);
                _properties.SetColor("_Color", color);
                _bodies[index].SetPropertyBlock(_properties);
            }
        }

        /// <summary>
        /// ミクロ地形の高さを持ち込まず、各表示用マスの中央にモデルを置きます。
        /// </summary>
        private Vector3 GetDisplayPosition(BoardManager board, int index, int x, int y)
        {
            Vector3 position = index == 0 ? board.GetMapHexCellPosition(x, y) : board.GetMacroPhaseHexCellPosition(x, y);
            Vector3 scale = index == 0 ? board.GetMapHexCellScale(x, y) : board.GetMacroPhaseHexCellScale(x, y);
            position.y += scale.y * 0.5f + Mathf.Abs(_unitScales[index].y);
            return position;
        }

        /// <summary>
        /// 所有する表示と三角形メッシュを破棄します。
        /// </summary>
        public void Dispose()
        {
            foreach (GameObject root in _roots)
            {
                if (root != null)
                {
                    UnityEngine.Object.Destroy(root);
                }
            }
            foreach (Mesh mesh in _meshes)
            {
                if (mesh != null)
                {
                    UnityEngine.Object.Destroy(mesh);
                }
            }
        }
    }
}
