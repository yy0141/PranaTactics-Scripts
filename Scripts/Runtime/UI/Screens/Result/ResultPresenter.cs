using System;
using System.Collections.Generic;

using PranaTactics.Match.Results;
using PranaTactics.Networking;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// リザルトのページ状態と遅延した戦績通知を管理します。
    /// </summary>
    public sealed class ResultPresenter : IDisposable
    {
        private readonly IOnlineService _online;
        private readonly Action _changed;
        private bool _isConnected;

        public int Page { get; private set; }
        public bool IsReturning { get; private set; }
        public string PageLabel => Page == 0 ? "01 / 02   TEAM RESULT" : "02 / 02   UNIT RECORD";

        /// <summary>
        /// 表示に必要な通知元を受け取ります。
        /// </summary>
        public ResultPresenter(IOnlineService online, Action changed)
        {
            _online = online;
            _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        }

        /// <summary>
        /// 再表示時の重複購読を防ぎながら通知を開始します。
        /// </summary>
        public void Connect()
        {
            if (_online != null && !_isConnected)
            {
                _online.RoomPropertiesChanged += OnRoomPropertiesChanged;
                _online.PlayerPropertiesChanged += OnPlayerPropertiesChanged;
                _isConnected = true;
            }
        }

        /// <summary>
        /// 画面を閉じる際に戦績通知を解除します。
        /// </summary>
        public void Dispose()
        {
            if (_online != null && _isConnected)
            {
                _online.RoomPropertiesChanged -= OnRoomPropertiesChanged;
                _online.PlayerPropertiesChanged -= OnPlayerPropertiesChanged;
                _isConnected = false;
            }
        }

        /// <summary>
        /// 保存済みの戦績へ最終同期を反映します。
        /// </summary>
        public MatchResultSnapshot Refresh()
        {
            MatchResultSession.RefreshOnline(_online);
            return MatchResultSession.Current;
        }

        /// <summary>
        /// 有効なページ範囲へ選択を補正します。
        /// </summary>
        public void SelectPage(int page)
        {
            if (!IsReturning)
            {
                Page = Math.Clamp(page, 0, 1);
            }
        }

        /// <summary>
        /// 復帰処理を一度だけ開始します。
        /// </summary>
        public bool TryBeginReturn()
        {
            if (IsReturning)
            {
                return false;
            }

            IsReturning = true;
            return true;
        }

        /// <summary>
        /// 試合結果に対応する変更だけを表示へ通知します。
        /// </summary>
        private void OnRoomPropertiesChanged(Dictionary<string, object> properties)
        {
            foreach (string key in properties.Keys)
            {
                if (key == MatchResultSession.k_RoundKey ||
                    key.StartsWith(MatchResultSession.k_RecordPrefix, StringComparison.Ordinal))
                {
                    _changed();
                    return;
                }
            }
        }

        /// <summary>
        /// 所有者から届いた最終戦績を同じ判定へ渡します。
        /// </summary>
        private void OnPlayerPropertiesChanged(OnlinePlayer player, Dictionary<string, object> properties)
        {
            OnRoomPropertiesChanged(properties);
        }
    }
}
