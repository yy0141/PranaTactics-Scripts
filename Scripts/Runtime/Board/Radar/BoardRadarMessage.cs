using System;

namespace PranaTactics.Board
{
    internal enum BoardRadarCommand
    {
        Request,
        Activated,
        Rejected,
        Ended
    }

    /// <summary>
    /// 所有スロットの発動要求とホストが確定した索敵条件を配送します。
    /// </summary>
    [Serializable]
    internal sealed class BoardRadarMessage
    {
        /// <summary>
        /// 再適用を防ぐ要求IDと命令です。
        /// </summary>
        public string Id;
        public BoardRadarCommand Command;

        /// <summary>
        /// 発動元Unitと装備スロットです。
        /// </summary>
        public int OwnerId;
        public bool IsMain;
        public int Slot;

        /// <summary>
        /// ホスト側の兵装データから確定する索敵条件です。
        /// </summary>
        public int TeamId;
        public float Radius;
        public float Duration;
    }
}
