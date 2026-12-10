using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

using PranaTactics.Board.Networking;
using PranaTactics.Core;
using PranaTactics.UI.Gameplay;

namespace PranaTactics.Board
{
    /// <summary>
    /// ボードを構成するヘックスセルの生成、保持、検索および
    /// ミニマップカメラの配置を管理します。
    /// </summary>
    public sealed class BoardManager : MonoBehaviour
    {
        /// <summary>
        /// マクロ・フェイズのボードを配置するワールド座標のX方向オフセットです。
        /// </summary>
        private const float k_MacroPhaseBoardXOffset = -3000.0f;

        /// <summary>
        /// マップ用ボードを配置するワールド座標のX方向オフセットです。
        /// </summary>
        private const float k_MapBoardXOffset = 3000.0f;

        /// <summary>
        /// 生成するヘックスセルのY軸回転角度です。
        /// </summary>
        private const float k_HexagonRotationY = 90.0f;

        /// <summary>
        /// マクロ・フェイズ用ヘックスセルのY方向スケールです。
        /// </summary>
        private const float k_MacroPhaseCellHeightScale = 0.001f;

        /// <summary>
        /// マップ用ヘックスセルのY方向スケールです。
        /// </summary>
        private const float k_MapCellHeightScale = k_MacroPhaseCellHeightScale;

        /// <summary>
        /// ミニマップカメラのX軸回転角度です。
        /// </summary>
        private const float k_MinimapCameraRotationX = 90.0f;

        /// <summary>
        /// ミニマップ全体を画面内に収めるための余白倍率です。
        /// </summary>
        private const float k_MinimapCameraMarginMultiplier = 1.05f;

        /// <summary>
        /// マクロ・フェイズおよびミクロ・フェイズのセル名に使用する区切り文字です。
        /// </summary>
        private const string k_PhaseCellNameSeparator = "/";

        /// <summary>
        /// マップ用セル名に使用する区切り文字です。
        /// </summary>
        private const string k_MapCellNameSeparator = "|";

        /// <summary>
        /// 各ヘックスセルから隣接する6方向への座標差分です。
        /// </summary>
        private static readonly Vector2Int[] s_AdjacentCoordinateOffsets =
        {
            new Vector2Int(0, -2),
            new Vector2Int(-1, -1),
            new Vector2Int(1, -1),
            new Vector2Int(-1, 1),
            new Vector2Int(1, 1),
            new Vector2Int(0, 2)
        };

        /// <summary>
        /// シーンで使用する対戦フィールドです。
        /// </summary>
        [SerializeField]
        private FieldDefinition _field;

        /// <summary>
        /// フィールド定義を使わないシーンの盤面設定です。
        /// </summary>
        [SerializeField]
        private BoardData _boardDataAsset;

        private GameObject _fieldTerrain;
        private Transform _fieldProjection;

        public FieldDefinition Field => _field;

        /// <summary>
        /// マクロ・フェイズ用ヘックスセルの親オブジェクトです。
        /// </summary>
        [SerializeField]
        private GameObject _macroPhaseHexagonRoot;

        /// <summary>
        /// ミクロ・フェイズ用ヘックスセルの親オブジェクトです。
        /// </summary>
        [SerializeField]
        private GameObject _microPhaseHexagonRoot;

        /// <summary>
        /// マップ用ヘックスセルの親オブジェクトです。
        /// </summary>
        [SerializeField]
        private GameObject _mapHexagonRoot;

        /// <summary>
        /// マップ用ヘックスセルとして生成するPrefabです。
        /// </summary>
        [SerializeField]
        private GameObject _mapHexagonPrefab;

        /// <summary>
        /// ミニマップの描画に使用するカメラオブジェクトです。
        /// </summary>
        [SerializeField]
        private GameObject _minimapCameraObject;

        /// <summary>
        /// ボード生成処理を他のクライアントと同期するネットワーク実装です。
        /// </summary>
        private IBoardNetwork _network;

        /// <summary>
        /// 現在使用しているボードデータです。
        /// </summary>
        private BoardData _boardData;

        /// <summary>
        /// ボードの中央に最も近いヘックスセルの座標です。
        /// </summary>
        private Vector2Int _centerCoordinate;

        /// <summary>
        /// 各座標に設定されている床の高さを保持する二次元マップです。
        /// </summary>
        private List<List<int>> _hexagonMap = new();

        /// <summary>
        /// マクロ・フェイズ用ヘックスセルを座標ごとに保持します。
        /// </summary>
        private readonly Dictionary<Vector2Int, HexCell>
            _macroPhaseHexCells = new();

        private Bounds _macroCameraBounds;

        private bool _hasMacroCameraBounds;

        /// <summary>
        /// マクロ専用の地図と高さ表示を管理します。
        /// </summary>
        private MacroBoardPresentation _macroPresentation;

        /// <summary>
        /// 全体マップとミニマップで共有する地図と、全体マップ専用の高さ文字です。
        /// </summary>
        private MacroBoardPresentation _mapPresentation;

        /// <summary>
        /// ミクロ・フェイズ用ヘックスセルを座標ごとに保持します。
        /// </summary>
        private readonly Dictionary<Vector2Int, HexCell>
            _microPhaseHexCells = new();

        /// <summary>
        /// マップ用ヘックスセルを座標ごとに保持します。
        /// </summary>
        private readonly Dictionary<Vector2Int, HexCell>
            _mapHexCells = new();

        public static BoardManager Instance
        {
            get; private set;
        }

        /// <summary>
        /// 現在のボードの配置間隔を使用してマス数をワールド距離へ変換します。
        /// </summary>
        /// <param name="cellCount">
        /// 原点からの射程を表すマス数です。
        /// </param>
        public float CellsToDistance(float cellCount)
        {
            if (_boardData == null)
            {
                throw new InvalidOperationException("ボードを初期化してから射程を計算してください。");
            }

            return BoardCellGeometry.CellsToDistance(cellCount, _boardData.Scale);
        }

        public event Action BoardCreated;

        public BoardTrapManager Traps { get; private set; }
        public BoardDecoyManager Decoys { get; private set; }
        public BoardRadarManager Radars { get; private set; }
        public BoardAccelerationManager Acceleration { get; private set; }

        /// <summary>
        /// BoardManagerのシングルトンインスタンスを設定します。
        /// </summary>
        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);

                return;
            }

            Instance = this;
            Traps = GetComponent<BoardTrapManager>();
            if (Traps == null)
            {
                Traps = gameObject.AddComponent<BoardTrapManager>();
            }
            Decoys = GetComponent<BoardDecoyManager>();
            if (Decoys == null)
            {
                Decoys = gameObject.AddComponent<BoardDecoyManager>();
            }
            Radars = GetComponent<BoardRadarManager>();
            if (Radars == null)
            {
                Radars = gameObject.AddComponent<BoardRadarManager>();
            }
            Acceleration = GetComponent<BoardAccelerationManager>();
            if (Acceleration == null)
            {
                Acceleration = gameObject.AddComponent<BoardAccelerationManager>();
            }
            if (GetComponent<MovementPathView>() == null)
            {
                gameObject.AddComponent<MovementPathView>();
            }
        }

        /// <summary>
        /// このインスタンスが破棄されたとき、
        /// シングルトンに保持されている参照を解除します。
        /// </summary>
        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// ボード生成に使用するネットワーク実装とボードデータを初期化します。
        /// </summary>
        /// <param name="network">
        /// ボード生成処理を同期するネットワーク実装です。
        /// </param>
        /// <param name="boardData">
        /// 使用するボード設定です。省略時はInspectorの設定を使用します。
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="network"/>が<c>null</c>の場合に発生します。
        /// </exception>
        public void Initialize(IBoardNetwork network, BoardData boardData = null)
        {
            if (network == null)
            {
                throw new ArgumentNullException(nameof(network));
            }

            _network = network;

            if (_field != null &&
                (_field.BoardData == null || _field.TerrainPrefab == null || _field.MapProjectionPrefab == null))
            {
                throw new InvalidOperationException($"{_field.name} の盤面・地形・地図Prefabを設定してください。");
            }

            BoardData selectedBoard = _field != null ? _field.BoardData : boardData ?? _boardDataAsset;
            if (_field != null && boardData != null && boardData != selectedBoard)
            {
                throw new InvalidOperationException($"{_field.name} に別の盤面を組み合わせることはできません。");
            }

            GameDataRepository.Instance.SetBoardData(selectedBoard);

            _boardData = GameDataRepository.Instance.GetBoardData();
            _hexagonMap = GameDataRepository.Instance.GetHexagonMap();
        }

        /// <summary>
        /// ボード中央に最も近いヘックスセルの座標を取得します。
        /// </summary>
        /// <returns>
        /// ボード中央に最も近いヘックスセルの座標です。
        /// </returns>
        public Vector2Int GetCenterCoordinate()
        {
            return _centerCoordinate;
        }

        /// <summary>
        /// ネットワークを通してボード生成を要求します。
        /// </summary>
        public void RequestBoardCreation()
        {
            if (_network == null)
            {
                Debug.LogWarning(
                    $"{nameof(BoardManager)}が初期化されていません。",
                    this);

                return;
            }

            _network.CreateBoard();
        }

        /// <summary>
        /// 現在生成されているすべてのヘックスセルを削除します。
        /// </summary>
        private void ClearBoard()
        {
            _macroPresentation?.Clear();
            _mapPresentation?.Clear();
            Traps?.ClearTraps();
            Decoys?.ClearDecoys();
            Radars?.ClearRadars();
            Acceleration?.ClearAcceleration();
            _hasMacroCameraBounds = false;
            DestroyChildren(_macroPhaseHexagonRoot);
            DestroyChildren(_microPhaseHexagonRoot);
            DestroyChildren(_mapHexagonRoot);

            _macroPhaseHexCells.Clear();
            _microPhaseHexCells.Clear();
            _mapHexCells.Clear();
        }

        /// <summary>
        /// 指定された親オブジェクトの子オブジェクトをすべて削除します。
        /// </summary>
        /// <param name="parentObject">
        /// 子オブジェクトを削除する親オブジェクトです。
        /// </param>
        private void DestroyChildren(GameObject parentObject)
        {
            if (parentObject == null)
            {
                return;
            }

            foreach (Transform child in parentObject.transform)
            {
                Destroy(child.gameObject);
            }
        }

        /// <summary>
        /// 読み込まれているボードデータに従って、
        /// マクロ・フェイズ、ミクロ・フェイズおよびミニマップ用のボードを生成します。
        /// </summary>
        public void CreateBoard()
        {
            if (!IsBoardConfigurationValid())
            {
                return;
            }

            ClearBoard();
            Transform mapSource = GetOrCreateFieldProjection();

            int height = _hexagonMap.Count;
            int width = _hexagonMap[0].Count;

            float horizontalDistance =
                BoardCellGeometry.GetHorizontalSpacing(_boardData.Scale);

            float verticalDistance =
                BoardCellGeometry.GetVerticalSpacing(_boardData.Scale);

            for (int yIndex = 0; yIndex < height; yIndex++)
            {
                for (int xIndex = 0; xIndex < width; xIndex++)
                {
                    int floor = _hexagonMap[yIndex][xIndex];
                    GameObject boardPrefab = GetBoardPrefab(floor);

                    if (boardPrefab == null)
                    {
                        continue;
                    }

                    Vector2Int coordinate =
                        new Vector2Int(
                            xIndex + 1,
                            yIndex + 1);

                    float positionX =
                        horizontalDistance * xIndex;

                    float positionZ =
                        -verticalDistance * yIndex;

                    CreateMacroPhaseHexCell(
                        boardPrefab,
                        coordinate,
                        floor,
                        positionX,
                        positionZ);

                    CreateMicroPhaseHexCell(
                        boardPrefab,
                        coordinate,
                        floor,
                        positionX,
                        positionZ);

                    CreateMapHexCell(
                        coordinate,
                        floor,
                        positionX,
                        positionZ);
                }
            }

            RefreshPresentation(mapSource);

            _centerCoordinate = CalculateCenterCoordinate();

            SetMinimapCamera();

            BoardCreated?.Invoke();
        }

        /// <summary>
        /// フィールドの地形と地図投影元を初回の盤面生成時に配置します。
        /// </summary>
        private Transform GetOrCreateFieldProjection()
        {
            if (_field == null)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    if (root.name == "Map-Buildings" && root.activeInHierarchy)
                    {
                        return root.transform;
                    }
                }
                return null;
            }

            if (_fieldTerrain == null)
            {
                _fieldTerrain = Instantiate(_field.TerrainPrefab, Vector3.zero, Quaternion.identity, transform);
            }
            if (_fieldProjection == null)
            {
                _fieldProjection = Instantiate(_field.MapProjectionPrefab,
                    Vector3.right * k_MapBoardXOffset, Quaternion.identity, transform).transform;
            }
            Physics.SyncTransforms();
            return _fieldProjection;
        }

        /// <summary>
        /// 全体マップ座標に配置された地形から、共通のマクロ・ミニマップ・全体マップを再生成します。
        /// </summary>
        /// <param name="mapSource">
        /// 描画を平面地図へ置き換える地形です。未指定時はマスの床データを使用します。
        /// </param>
        public void RefreshPresentation(Transform mapSource)
        {
            if (_macroPresentation == null)
            {
                _macroPresentation = gameObject.AddComponent<MacroBoardPresentation>();
            }

            _macroPresentation.Initialize(_macroPhaseHexCells, mapSource,
                Vector3.right * (k_MacroPhaseBoardXOffset - k_MapBoardXOffset));

            if (_mapPresentation == null)
            {
                var owner = new GameObject("Tactical City Presentation");
                owner.transform.SetParent(transform, false);
                _mapPresentation = owner.AddComponent<MacroBoardPresentation>();
            }

            Camera fullMapCamera = _minimapCameraObject != null ? _minimapCameraObject.GetComponent<Camera>() : null;
            _mapPresentation.Initialize(_mapHexCells, mapSource,
                Vector3.zero, true, fullMapCamera);
        }

        public bool AreMacroHeightsVisible => _macroPresentation != null && _macroPresentation.AreHeightsVisible;

        /// <summary>
        /// マクロ地図の屋根高さ表示を切り替えます。
        /// </summary>
        public void ToggleMacroHeights()
        {
            _macroPresentation?.ToggleHeights();
        }

        /// <summary>
        /// 全体マップ専用の屋根高さ表示を切り替えます。
        /// </summary>
        public void ToggleMapHeights()
        {
            _mapPresentation?.ToggleHeights();
        }

        /// <summary>
        /// マクロカメラの移動後に高さ文字の画面サイズを補正します。
        /// </summary>
        public void UpdateMacroHeightScale(Camera camera, float zoomOut)
        {
            _macroPresentation?.UpdateHeightLabelScale(camera, zoomOut);
        }

        /// <summary>
        /// ボード生成に必要なデータと参照が設定されているか確認します。
        /// </summary>
        /// <returns>
        /// ボードを生成できる場合は<c>true</c>、
        /// それ以外の場合は<c>false</c>です。
        /// </returns>
        private bool IsBoardConfigurationValid()
        {
            if (_boardData == null)
            {
                Debug.LogWarning(
                    "BoardDataが読み込まれていません。",
                    this);

                return false;
            }

            if (_hexagonMap == null ||
                _hexagonMap.Count == 0 ||
                _hexagonMap[0] == null ||
                _hexagonMap[0].Count == 0)
            {
                Debug.LogWarning(
                    "ヘックスマップのデータが設定されていません。",
                    this);

                return false;
            }

            int width = _hexagonMap[0].Count;

            foreach (List<int> row in _hexagonMap)
            {
                if (row == null || row.Count != width)
                {
                    Debug.LogWarning(
                        "ヘックスマップの各行の要素数が一致していません。",
                        this);

                    return false;
                }
            }

            if (_macroPhaseHexagonRoot == null ||
                _microPhaseHexagonRoot == null ||
                _mapHexagonRoot == null)
            {
                Debug.LogWarning(
                    "ヘックスセルの親オブジェクトが設定されていません。",
                    this);

                return false;
            }

            if (_mapHexagonPrefab == null)
            {
                Debug.LogWarning(
                    "ミニマップ用ヘックスセルのPrefabが設定されていません。",
                    this);

                return false;
            }

            return true;
        }

        /// <summary>
        /// マクロ・フェイズ用のヘックスセルを生成します。
        /// </summary>
        /// <param name="prefab">
        /// 生成するヘックスセルのPrefabです。
        /// </param>
        /// <param name="coordinate">
        /// ヘックスマップ上の座標です。
        /// </param>
        /// <param name="floor">
        /// セルに設定する床の高さです。
        /// </param>
        /// <param name="positionX">
        /// 基準となるX座標です。
        /// </param>
        /// <param name="positionZ">
        /// セルを配置するZ座標です。
        /// </param>
        private void CreateMacroPhaseHexCell(
            GameObject prefab,
            Vector2Int coordinate,
            int floor,
            float positionX,
            float positionZ)
        {
            Vector3 position =
                new Vector3(
                    k_MacroPhaseBoardXOffset - positionX,
                    0.0f,
                    positionZ);

            Vector3 scale =
                new Vector3(
                    _boardData.Scale,
                    k_MacroPhaseCellHeightScale,
                    _boardData.Scale);

            HexCell cell = CreateHexCell(
                prefab,
                _macroPhaseHexagonRoot.transform,
                coordinate,
                floor,
                position,
                scale,
                k_PhaseCellNameSeparator);

            if (cell != null)
            {
                _macroPhaseHexCells.Add(coordinate, cell);
            }
        }

        /// <summary>
        /// ミクロ・フェイズ用のヘックスセルを生成します。
        /// </summary>
        /// <param name="prefab">
        /// 生成するヘックスセルのPrefabです。
        /// </param>
        /// <param name="coordinate">
        /// ヘックスマップ上の座標です。
        /// </param>
        /// <param name="floor">
        /// セルに設定する床の高さです。
        /// </param>
        /// <param name="positionX">
        /// 基準となるX座標です。
        /// </param>
        /// <param name="positionZ">
        /// セルを配置するZ座標です。
        /// </param>
        private void CreateMicroPhaseHexCell(
            GameObject prefab,
            Vector2Int coordinate,
            int floor,
            float positionX,
            float positionZ)
        {
            Vector3 position =
                new Vector3(
                    -positionX,
                    0.0f,
                    positionZ);

            Vector3 scale =
                new Vector3(
                    _boardData.Scale,
                    prefab.transform.localScale.y,
                    _boardData.Scale);

            if (_boardData.SurfaceData != null &&
                _boardData.SurfaceData.TryGetHeight(_boardData.BoardJson, coordinate, out float surfaceHeight))
            {
                MeshFilter filter = prefab.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null && filter.sharedMesh.bounds.max.y > 0.0001f)
                {
                    scale.y = (surfaceHeight - position.y) / filter.sharedMesh.bounds.max.y;
                }
            }

            HexCell cell = CreateHexCell(
                prefab,
                _microPhaseHexagonRoot.transform,
                coordinate,
                floor,
                position,
                scale,
                k_PhaseCellNameSeparator);

            if (cell != null)
            {
                _microPhaseHexCells.Add(coordinate, cell);
            }
        }

        /// <summary>
        /// ミニマップ用のヘックスセルを生成します。
        /// </summary>
        /// <param name="coordinate">
        /// ヘックスマップ上の座標です。
        /// </param>
        /// <param name="floor">
        /// セルに設定する床の高さです。
        /// </param>
        /// <param name="positionX">
        /// 基準となるX座標です。
        /// </param>
        /// <param name="positionZ">
        /// セルを配置するZ座標です。
        /// </param>
        private void CreateMapHexCell(
            Vector2Int coordinate,
            int floor,
            float positionX,
            float positionZ)
        {
            Vector3 position =
                new Vector3(
                    k_MapBoardXOffset - positionX,
                    0.0f,
                    positionZ);

            Vector3 scale =
                new Vector3(
                    _boardData.Scale,
                    k_MapCellHeightScale,
                    _boardData.Scale);

            HexCell cell = CreateHexCell(
                _mapHexagonPrefab,
                _mapHexagonRoot.transform,
                coordinate,
                floor,
                position,
                scale,
                k_MapCellNameSeparator);

            if (cell != null)
            {
                cell.SetOutlineEnabled(false);
                _mapHexCells.Add(coordinate, cell);
            }
        }

        /// <summary>
        /// 指定された情報に従ってヘックスセルを生成し、初期化します。
        /// </summary>
        /// <param name="prefab">
        /// 生成するヘックスセルのPrefabです。
        /// </param>
        /// <param name="parent">
        /// 生成したヘックスセルを配置する親Transformです。
        /// </param>
        /// <param name="coordinate">
        /// ヘックスマップ上の座標です。
        /// </param>
        /// <param name="floor">
        /// セルに設定する床の高さです。
        /// </param>
        /// <param name="position">
        /// セルを配置するワールド座標です。
        /// </param>
        /// <param name="scale">
        /// セルに設定するローカルスケールです。
        /// </param>
        /// <param name="nameSeparator">
        /// セル名の座標間に使用する区切り文字です。
        /// </param>
        /// <returns>
        /// 生成されたHexCellです。
        /// HexCellがPrefabに存在しない場合は<c>null</c>です。
        /// </returns>
        private HexCell CreateHexCell(
            GameObject prefab,
            Transform parent,
            Vector2Int coordinate,
            int floor,
            Vector3 position,
            Vector3 scale,
            string nameSeparator)
        {
            GameObject cellObject = Instantiate(
                prefab,
                position,
                Quaternion.Euler(
                    0.0f,
                    k_HexagonRotationY,
                    0.0f),
                parent);

            cellObject.transform.localScale = scale;
            cellObject.name =
                $"{coordinate.x}{nameSeparator}{coordinate.y}";

            if (!cellObject.TryGetComponent(
                    out HexCell cell))
            {
                Debug.LogWarning(
                    $"{prefab.name}に{nameof(HexCell)}が設定されていません。",
                    prefab);

                Destroy(cellObject);

                return null;
            }

            cell.SetFloor(floor);
            cell.SetCoordinate(
                coordinate.x,
                coordinate.y);

            return cell;
        }

        /// <summary>
        /// マクロ・フェイズ用ボードの幾何学的中心に最も近いセル座標を計算します。
        /// </summary>
        /// <returns>
        /// ボードの中心に最も近いセル座標です。
        /// セルが存在しない場合は<see cref="Vector2Int.zero"/>です。
        /// </returns>
        private Vector2Int CalculateCenterCoordinate()
        {
            if (_macroPhaseHexCells.Count == 0)
            {
                return Vector2Int.zero;
            }

            Vector3 centerPosition = Vector3.zero;

            foreach (
                KeyValuePair<Vector2Int, HexCell> pair
                in _macroPhaseHexCells)
            {
                centerPosition += pair.Value.transform.position;
            }

            centerPosition /= _macroPhaseHexCells.Count;

            float minimumDistance = float.MaxValue;
            Vector2Int closestCoordinate = Vector2Int.zero;

            foreach (
                KeyValuePair<Vector2Int, HexCell> pair
                in _macroPhaseHexCells)
            {
                float distance =
                    Vector3.SqrMagnitude(
                        pair.Value.transform.position -
                        centerPosition);

                if (distance >= minimumDistance)
                {
                    continue;
                }

                minimumDistance = distance;
                closestCoordinate = pair.Key;
            }

            return closestCoordinate;
        }

        /// <summary>
        /// Macro盤面のセル端を含む描画範囲を取得し、カメラ用にキャッシュします。
        /// </summary>
        public bool TryGetMacroCameraBounds(out Bounds bounds)
        {
            if (!_hasMacroCameraBounds)
            {
                foreach (HexCell cell in _macroPhaseHexCells.Values)
                {
                    if (cell == null)
                    {
                        continue;
                    }

                    foreach (Renderer renderer in cell.GetComponentsInChildren<Renderer>())
                    {
                        if (!_hasMacroCameraBounds)
                        {
                            _macroCameraBounds = renderer.bounds;
                            _hasMacroCameraBounds = true;
                        }
                        else
                        {
                            _macroCameraBounds.Encapsulate(renderer.bounds);
                        }
                    }
                }
            }

            bounds = _macroCameraBounds;

            return _hasMacroCameraBounds;
        }

        /// <summary>
        /// ミニマップ全体が画面内に収まるようにカメラの位置と向きを設定します。
        /// </summary>
        private void SetMinimapCamera()
        {
            if (_mapHexCells.Count == 0)
            {
                Debug.LogWarning(
                    "ミニマップ用ヘックスセルが生成されていません。",
                    this);

                return;
            }

            if (_minimapCameraObject == null)
            {
                Debug.LogWarning(
                    "ミニマップ用カメラが設定されていません。",
                    this);

                return;
            }

            if (!_minimapCameraObject.TryGetComponent(
                    out Camera mapCamera))
            {
                Debug.LogWarning(
                    "ミニマップ用オブジェクトにCameraが設定されていません。",
                    _minimapCameraObject);

                return;
            }

            Vector3 centerPosition = Vector3.zero;

            float minimumX = float.MaxValue;
            float maximumX = float.MinValue;
            float minimumZ = float.MaxValue;
            float maximumZ = float.MinValue;

            foreach (HexCell cell in _mapHexCells.Values)
            {
                Vector3 cellPosition = cell.transform.position;

                centerPosition += cellPosition;

                minimumX = Mathf.Min(
                    minimumX,
                    cellPosition.x);

                maximumX = Mathf.Max(
                    maximumX,
                    cellPosition.x);

                minimumZ = Mathf.Min(
                    minimumZ,
                    cellPosition.z);

                maximumZ = Mathf.Max(
                    maximumZ,
                    cellPosition.z);
            }

            centerPosition /= _mapHexCells.Count;

            float boardWidth = maximumX - minimumX;
            float boardHeight = maximumZ - minimumZ;

            float verticalFieldOfViewRadians =
                mapCamera.fieldOfView *
                Mathf.Deg2Rad;

            float verticalDistance =
                boardHeight /
                (2.0f *
                Mathf.Tan(verticalFieldOfViewRadians / 2.0f));

            float horizontalDistance =
                boardWidth /
                (2.0f *
                Mathf.Tan(verticalFieldOfViewRadians / 2.0f) *
                mapCamera.aspect);

            float cameraDistance =
                Mathf.Max(
                    verticalDistance,
                    horizontalDistance) *
                k_MinimapCameraMarginMultiplier;

            _minimapCameraObject.transform.position =
                centerPosition +
                Vector3.up * cameraDistance;

            _minimapCameraObject.transform.rotation =
                Quaternion.Euler(
                    k_MinimapCameraRotationX,
                    0.0f,
                    0.0f);
        }

        /// <summary>
        /// 指定された床の高さに対応するヘックスセルのPrefabを取得します。
        /// </summary>
        /// <param name="floor">
        /// 取得するヘックスセルの床の高さです。
        /// </param>
        /// <returns>
        /// 床の高さに対応するPrefabです。
        /// 対応するPrefabがない場合は<c>null</c>です。
        /// </returns>
        public GameObject GetBoardPrefab(int floor)
        {
            return _boardData.GetSpacePrefab(floor);
        }

        /// <summary>
        /// 指定された座標にヘックスセルが存在するか確認します。
        /// </summary>
        /// <param name="x">
        /// 確認するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 確認するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルが存在する場合は<c>true</c>、
        /// それ以外の場合は<c>false</c>です。
        /// </returns>
        public bool ContainsHexCell(int x, int y)
        {
            return _macroPhaseHexCells.ContainsKey(
                new Vector2Int(x, y));
        }

        /// <summary>
        /// ボードの横方向のセル数を取得します。
        /// </summary>
        /// <returns>
        /// ボードの横方向のセル数です。
        /// マップが存在しない場合は0です。
        /// </returns>
        public int GetBoardWidth()
        {
            if (_hexagonMap == null ||
                _hexagonMap.Count == 0 ||
                _hexagonMap[0] == null)
            {
                return 0;
            }

            return _hexagonMap[0].Count;
        }

        /// <summary>
        /// ボードの縦方向のセル数を取得します。
        /// </summary>
        /// <returns>
        /// ボードの縦方向のセル数です。
        /// </returns>
        public int GetBoardHeight()
        {
            return _hexagonMap?.Count ?? 0;
        }

        /// <summary>
        /// 指定された座標のマクロ・フェイズ用ヘックスセルを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// 指定された座標のHexCellです。
        /// セルが存在しない場合は<c>null</c>です。
        /// </returns>
        public HexCell GetMacroPhaseHexCell(int x, int y)
        {
            _macroPhaseHexCells.TryGetValue(
                new Vector2Int(x, y),
                out HexCell cell);

            return cell;
        }

        /// <summary>
        /// 指定された座標のミクロ・フェイズ用ヘックスセルを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// 指定された座標のHexCellです。
        /// セルが存在しない場合は<c>null</c>です。
        /// </returns>
        public HexCell GetMicroPhaseHexCell(int x, int y)
        {
            _microPhaseHexCells.TryGetValue(
                new Vector2Int(x, y),
                out HexCell cell);

            return cell;
        }

        /// <summary>
        /// 指定された座標のミニマップ用ヘックスセルを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// 指定された座標のHexCellです。
        /// セルが存在しない場合は<c>null</c>です。
        /// </returns>
        public HexCell GetMapHexCell(int x, int y)
        {
            _mapHexCells.TryGetValue(
                new Vector2Int(x, y),
                out HexCell cell);

            return cell;
        }

        /// <summary>
        /// ミニマップの描画に使用するカメラオブジェクトを取得します。
        /// </summary>
        /// <returns>
        /// ミニマップ用カメラオブジェクトです。
        /// </returns>
        public GameObject GetMinimapCameraObject()
        {
            return _minimapCameraObject;
        }

        /// <summary>
        /// 指定された座標のマクロ・フェイズ用セルの位置を取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールド座標です。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMacroPhaseHexCellPosition(int x, int y)
        {
            return GetHexCellPosition(
                _macroPhaseHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定された座標のミクロ・フェイズ用セルの位置を取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールド座標です。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMicroPhaseHexCellPosition(int x, int y)
        {
            return GetHexCellPosition(
                _microPhaseHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定マスの設置位置を、焼き込み済みの地形高を優先して取得します。
        /// </summary>
        internal bool TryGetMicroPhaseSurfacePosition(Vector2Int coordinate, out Vector3 position)
        {
            position = default;
            if (!_microPhaseHexCells.TryGetValue(coordinate, out HexCell cell) || cell == null)
            {
                return false;
            }

            BoardSurfaceData surfaces = _boardData != null ? _boardData.SurfaceData : null;
            if (surfaces != null && surfaces.TryGetHeight(_boardData.BoardJson, coordinate, out float height))
            {
                position = cell.transform.position;
                position.y = height;
                return true;
            }

            return cell.TryGetSurfacePosition(out position);
        }

        /// <summary>
        /// 指定された座標のミニマップ用セルの位置を取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールド座標です。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMapHexCellPosition(int x, int y)
        {
            return GetHexCellPosition(
                _mapHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定された辞書からヘックスセルのワールド座標を取得します。
        /// </summary>
        /// <param name="cells">
        /// ヘックスセルを座標ごとに保持する辞書です。
        /// </param>
        /// <param name="coordinate">
        /// 取得するヘックスセルの座標です。
        /// </param>
        /// <returns>
        /// ヘックスセルのワールド座標です。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        private Vector3 GetHexCellPosition(
            IReadOnlyDictionary<Vector2Int, HexCell> cells,
            Vector2Int coordinate)
        {
            if (!cells.TryGetValue(
                    coordinate,
                    out HexCell cell))
            {
                return Vector3.zero;
            }

            return cell.transform.position;
        }

        /// <summary>
        /// 指定された座標のマクロ・フェイズ用セルのスケールを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールドスケールです。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMacroPhaseHexCellScale(int x, int y)
        {
            return GetHexCellScale(
                _macroPhaseHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定された座標のミクロ・フェイズ用セルのスケールを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールドスケールです。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMicroPhaseHexCellScale(int x, int y)
        {
            return GetHexCellScale(
                _microPhaseHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定された座標のミニマップ用セルのスケールを取得します。
        /// </summary>
        /// <param name="x">
        /// 取得するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 取得するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのワールドスケールです。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        public Vector3 GetMapHexCellScale(int x, int y)
        {
            return GetHexCellScale(
                _mapHexCells,
                new Vector2Int(x, y));
        }

        /// <summary>
        /// 指定された辞書からヘックスセルのワールドスケールを取得します。
        /// </summary>
        /// <param name="cells">
        /// ヘックスセルを座標ごとに保持する辞書です。
        /// </param>
        /// <param name="coordinate">
        /// 取得するヘックスセルの座標です。
        /// </param>
        /// <returns>
        /// ヘックスセルのワールドスケールです。
        /// セルが存在しない場合は<see cref="Vector3.zero"/>です。
        /// </returns>
        private Vector3 GetHexCellScale(
            IReadOnlyDictionary<Vector2Int, HexCell> cells,
            Vector2Int coordinate)
        {
            if (!cells.TryGetValue(
                    coordinate,
                    out HexCell cell))
            {
                return Vector3.zero;
            }

            return cell.transform.lossyScale;
        }

        /// <summary>
        /// 指定されたセルが移動可能な状態か確認します。
        /// </summary>
        /// <param name="x">
        /// 確認するセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 確認するセルのY座標です。
        /// </param>
        /// <returns>
        /// セルのアウトラインが有効な場合は<c>true</c>、
        /// それ以外の場合は<c>false</c>です。
        /// </returns>
        public bool IsMovable(int x, int y)
        {
            HexCell cell = GetMacroPhaseHexCell(x, y);

            return cell != null &&
                cell.IsOutlineEnabled();
        }

        /// <summary>
        /// 指定された座標に隣接する6方向の座標を取得します。
        /// </summary>
        /// <param name="x">
        /// 基準となるセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 基準となるセルのY座標です。
        /// </param>
        /// <returns>
        /// 基準座標に隣接する6つの座標です。
        /// ボード外の座標が含まれる場合があります。
        /// </returns>
        public List<Vector2Int> GetAdjacentHexCellCoordinates(
            int x,
            int y)
        {
            Vector2Int origin = new Vector2Int(x, y);

            List<Vector2Int> adjacentCoordinates =
                new List<Vector2Int>(
                    s_AdjacentCoordinateOffsets.Length);

            foreach (
                Vector2Int offset
                in s_AdjacentCoordinateOffsets)
            {
                adjacentCoordinates.Add(origin + offset);
            }

            return adjacentCoordinates;
        }

        /// <summary>
        /// 指定されたマクロ・フェイズ用ヘックスセルのアウトラインを有効にします。
        /// </summary>
        /// <param name="x">
        /// 対象となるセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 対象となるセルのY座標です。
        /// </param>
        public void EnableHexCellOutline(int x, int y)
        {
            HexCell cell = GetMacroPhaseHexCell(x, y);

            if (cell == null)
            {
                return;
            }

            cell.SetOutlineEnabled(true);
        }

        /// <summary>
        /// 指定されたマクロ・フェイズ用ヘックスセルのアウトラインを無効にします。
        /// </summary>
        /// <param name="x">
        /// 対象となるセルのX座標です。
        /// </param>
        /// <param name="y">
        /// 対象となるセルのY座標です。
        /// </param>
        public void DisableHexCellOutline(int x, int y)
        {
            HexCell cell = GetMacroPhaseHexCell(x, y);

            if (cell == null)
            {
                return;
            }

            cell.SetOutlineEnabled(false);
        }
    }
}
