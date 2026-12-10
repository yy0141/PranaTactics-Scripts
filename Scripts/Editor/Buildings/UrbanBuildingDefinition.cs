using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    public enum UrbanBuildingKind
    {
        House,
        Warehouse,
        Carport,
        Apartment
    }

    /// <summary>
    /// 既存盤面の寸法を保った建物の生成条件を保存します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Urban Building Definition")]
    public sealed class UrbanBuildingDefinition : ScriptableObject
    {
        /// <summary>
        /// 建物の種類です。
        /// </summary>
        [SerializeField] private UrbanBuildingKind _kind;

        /// <summary>
        /// 1マスのワールド寸法です。
        /// </summary>
        [Min(0.1f)] [SerializeField] private float _cellSize = 10.973f;

        /// <summary>
        /// 外周を反時計回りに並べた、マス単位の平面輪郭です。
        /// </summary>
        [SerializeField] private Vector2[] _footprint =
        {
            new Vector2(-1, -1), new Vector2(1, -1),
            new Vector2(1, 1), new Vector2(-1, 1)
        };

        /// <summary>
        /// 1階分の高さを平面マスの長さで表した値です。平面の1マスに揃える必要はありません。
        /// </summary>
        [Min(0.2f)] [SerializeField] private float _levelHeight = 1.0f;

        /// <summary>
        /// 建物の高さ段数です。
        /// </summary>
        [Range(1, 5)] [SerializeField] private int _levels = 1;

        /// <summary>
        /// 屋根上端から軒までの高低差です。マス単位で指定します。
        /// </summary>
        [Min(0)] [SerializeField] private float _roofRise = 0.15f;

        /// <summary>
        /// 外壁から屋根を張り出す距離です。マス単位で指定します。
        /// </summary>
        [Min(0)] [SerializeField] private float _roofOverhang = 0.1f;

        /// <summary>
        /// 外壁の色です。
        /// </summary>
        [SerializeField] private Color _wallColor = new Color(0.82f, 0.74f, 0.61f);

        /// <summary>
        /// 屋根の色です。
        /// </summary>
        [SerializeField] private Color _roofColor = new Color(0.3f, 0.38f, 0.43f);

        public UrbanBuildingKind Kind => _kind;
        public float CellSize => _cellSize;
        public Vector2[] Footprint => (Vector2[])_footprint.Clone();
        public float Height => _levelHeight * _levels;
        public float LevelHeight => _levelHeight;
        public int Levels => _levels;
        public float RoofRise => _roofRise;
        public float RoofOverhang => _kind == UrbanBuildingKind.Carport ? 0 : _roofOverhang;
        public Color WallColor => _wallColor;
        public Color RoofColor => _roofColor;

        /// <summary>
        /// 試作用の定義を既存盤面の基準寸法から初期化します。
        /// </summary>
        internal void Initialize(UrbanBuildingKind kind, Vector2[] footprint, float cellSize,
            float levelHeight, int levels, float roofRise, Color wallColor, Color roofColor)
        {
            _kind = kind;
            _footprint = (Vector2[])footprint.Clone();
            _cellSize = cellSize;
            _levelHeight = levelHeight;
            _levels = levels;
            _roofRise = roofRise;
            _roofOverhang = kind == UrbanBuildingKind.Apartment || kind == UrbanBuildingKind.House ? 0.25f :
                kind == UrbanBuildingKind.Warehouse ? 0.12f : 0.1f;
            _wallColor = wallColor;
            _roofColor = roofColor;
        }
    }
}
