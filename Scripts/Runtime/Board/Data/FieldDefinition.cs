using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// 対戦フィールドの盤面と、ミクロ・地図表示に使う地形をまとめます。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Board/Field Definition")]
    public sealed class FieldDefinition : ScriptableObject
    {
        [SerializeField]
        private BoardData _boardData;

        [SerializeField]
        private GameObject _terrainPrefab;

        [SerializeField]
        private GameObject _mapProjectionPrefab;

        public BoardData BoardData => _boardData;
        public GameObject TerrainPrefab => _terrainPrefab;
        public GameObject MapProjectionPrefab => _mapProjectionPrefab;
    }
}
