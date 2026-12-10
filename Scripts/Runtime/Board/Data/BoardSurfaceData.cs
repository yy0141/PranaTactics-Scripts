using System;
using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// 論理段数と独立した、焼き込み済みの各マスの接地高を保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Board/Surface Data")]
    public sealed class BoardSurfaceData : ScriptableObject
    {
        /// <summary>
        /// この採寸結果に対応する盤面です。
        /// </summary>
        [SerializeField] private TextAsset _boardJson;

        /// <summary>
        /// 配列の幅です。
        /// </summary>
        [SerializeField] private int _width;

        /// <summary>
        /// 行優先で記録したワールド接地高です。存在しないマスは負数です。
        /// </summary>
        [SerializeField] private float[] _heights = Array.Empty<float>();

        /// <summary>
        /// 対応する盤面の1始まり座標から接地高を取得します。
        /// </summary>
        public bool TryGetHeight(TextAsset boardJson, Vector2Int coordinate, out float height)
        {
            height = 0;
            if (_boardJson != boardJson || _width <= 0 || coordinate.x < 1 ||
                coordinate.x > _width || coordinate.y < 1)
            {
                return false;
            }
            int index = (coordinate.y - 1) * _width + coordinate.x - 1;
            if (index >= _heights.Length || !float.IsFinite(_heights[index]) || _heights[index] < 0)
            {
                return false;
            }
            height = _heights[index];
            return true;
        }
    }
}
