using UnityEngine;

namespace PranaTactics.Board
{
    /// <summary>
    /// 確定した移動区間を全端末で補間し、表示用の位置を取得します。
    /// </summary>
    internal sealed class BoardDecoyState
    {
        public BoardDecoyMessage Data { get; private set; }
        public float Progress => Data.Duration > 0.0f ? Mathf.Clamp01(Data.Elapsed / Data.Duration) : 1.0f;
        public Vector3 Position => Vector3.Lerp(Data.From, Data.To, Progress);
        public Vector2Int Coordinate => Progress >= 1.0f
            ? new Vector2Int(Data.TargetX, Data.TargetY) : new Vector2Int(Data.X, Data.Y);

        /// <summary>
        /// 生成時の確定情報を内部所有します。
        /// </summary>
        public BoardDecoyState(BoardDecoyMessage data)
        {
            Data = data.Copy(data.Command);
        }

        /// <summary>
        /// 未到着の移動を最後の確定マスの中心で終了します。
        /// </summary>
        public void SnapToCell(Vector2Int coordinate, Vector3 position)
        {
            Data.X = coordinate.x;
            Data.Y = coordinate.y;
            Data.TargetX = coordinate.x;
            Data.TargetY = coordinate.y;
            Data.From = position;
            Data.To = position;
            Data.Duration = 0.0f;
            Data.Elapsed = 0.0f;
        }

        /// <summary>
        /// 古いスナップショットを破棄し、最新の移動状態だけを適用します。
        /// </summary>
        public void ApplyMotion(BoardDecoyMessage message)
        {
            if (message.Revision <= Data.Revision)
            {
                return;
            }
            Data.From = message.From;
            Data.To = message.To;
            Data.X = message.X;
            Data.Y = message.Y;
            Data.TargetX = message.TargetX;
            Data.TargetY = message.TargetY;
            Data.Duration = message.Duration;
            Data.Elapsed = message.Elapsed;
            Data.Revision = message.Revision;
        }
    }
}
