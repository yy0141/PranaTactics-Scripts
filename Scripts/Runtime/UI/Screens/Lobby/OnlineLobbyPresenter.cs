using System;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ロビーのマッチング状態とルーム操作の表示条件を管理します。
    /// </summary>
    public sealed class OnlineLobbyPresenter
    {
        private readonly Func<bool> _isSolo;

        public bool IsMatchmaking { get; private set; }
        public bool ShowRoomButton => !_isSolo();
        public event Action<bool> MatchmakingChanged;

        /// <summary>
        /// 選択中のプレイ方式の取得元を受け取ります。
        /// </summary>
        public OnlineLobbyPresenter(Func<bool> isSolo)
        {
            _isSolo = isSolo ?? throw new ArgumentNullException(nameof(isSolo));
        }

        /// <summary>
        /// 状態が変更された場合だけ表示へ通知します。
        /// </summary>
        public void SetMatchmaking(bool matching)
        {
            if (IsMatchmaking != matching)
            {
                IsMatchmaking = matching;
                MatchmakingChanged?.Invoke(matching);
            }
        }
    }
}
