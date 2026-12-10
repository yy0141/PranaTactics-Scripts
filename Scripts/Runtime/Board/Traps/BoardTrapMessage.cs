namespace PranaTactics.Board
{
    /// <summary>
    /// 対象Unitに公開された発動予兆だけを、通信命令とは独立して回避処理へ渡します。
    /// </summary>
    public sealed class BoardTrapThreat
    {
        public int X { get; }
        public int Y { get; }
        public float Radius { get; }
        public float RemainingSeconds { get; }

        /// <summary>
        /// 確定した検知の位置、効果半径と発動までの時間をコピーします。
        /// </summary>
        public BoardTrapThreat(int x, int y, float radius, float remainingSeconds)
        {
            X = x;
            Y = y;
            Radius = radius;
            RemainingSeconds = remainingSeconds;
        }
    }

    public enum BoardTrapCommand
    {
        RequestPlacement,
        Placed,
        Rejected,
        Triggered,
        Activated
    }

    /// <summary>
    /// ボードの罠設置、検知と発動を同期する値だけの通信データです。
    /// </summary>
    public sealed class BoardTrapMessage
    {
        public BoardTrapCommand Command { get; set; }
        public string TrapId { get; set; }
        public int OwnerId { get; set; }
        public int OwnerTeamId { get; set; }
        public bool IsMain { get; set; }
        public int Slot { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Floor { get; set; }
        public int Range { get; set; }
        public float ActivationDelay { get; set; }
        public string PrefabPath { get; set; }
        public string SoundProfileId { get; set; }
        public int TargetId { get; set; } = -1;
        public int SourceControl { get; set; } = -1;
        public float WeaponAttackMultiplier { get; set; } = 1.0f;
    }
}
