using System;
using UnityEngine;

namespace PranaTactics.Board
{
    public enum BoardDecoyCommand
    {
        Request,
        Created,
        Rejected,
        Motion,
        Discovered,
        Removed,
        RequestDiscovery
    }

    /// <summary>
    /// ホストで確定するデコイの生成、移動、チーム別識別と消滅の通信データです。
    /// </summary>
    [Serializable]
    public sealed class BoardDecoyMessage
    {
        public BoardDecoyCommand Command;
        public string Id;
        public string CharacterName;
        public int OwnerId;
        public int TeamId;
        public bool IsMain;
        public int Slot;
        public int CreatedTurn;
        public int ExpiresTurn;
        public int ObserverTeamId;
        public int ObserverId;
        public int X;
        public int Y;
        public int TargetX;
        public int TargetY;
        public Vector3 From;
        public Vector3 To;
        public Vector3 BodySize;
        public Vector3 BodyCenterOffset;
        public float Duration;
        public float Elapsed;
        public float MoveSpeed;
        public float WalkSpeed;
        public float MinimumStop;
        public float MaximumStop;
        public int MaximumClimb;
        public int Revision;

        /// <summary>
        /// 内部の移動時間を通信先と共有しない独立したメッセージを作ります。
        /// </summary>
        internal BoardDecoyMessage Copy(BoardDecoyCommand command)
        {
            var result = (BoardDecoyMessage)MemberwiseClone();
            result.Command = command;
            return result;
        }
    }
}
