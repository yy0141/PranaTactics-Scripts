using System;

namespace PranaTactics.Board
{
    internal enum BoardAccelerationCommand
    {
        Request,
        Activated,
        Rejected,
        Ended,
        Cancel
    }

    /// <summary>
    /// 発動元とホストが確定した加速条件、終了時の硬直を配送します。
    /// </summary>
    [Serializable]
    internal sealed class BoardAccelerationMessage
    {
        /// <summary>
        /// 重複適用を防ぐ要求IDと命令です。
        /// </summary>
        public string Id;
        public BoardAccelerationCommand Command;

        /// <summary>
        /// 所有Unitと発動元の装備スロットです。
        /// </summary>
        public int OwnerId;
        public bool IsMain;
        public int Slot;

        /// <summary>
        /// ホスト側の兵装データから確定した効果と終了時の硬直条件です。
        /// </summary>
        public float Speed;
        public float MaximumJumpSpeedMultiplier;
        public float Duration;
        public float Recovery;
        public bool ApplyRecovery;
    }
}
