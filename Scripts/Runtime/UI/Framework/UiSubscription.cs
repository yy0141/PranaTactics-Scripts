using System;

namespace PranaTactics.UI
{
    /// <summary>
    /// Presenterの有効期間に対応した購読と解除を一度ずつ実行します。
    /// </summary>
    public sealed class UiSubscription : IDisposable
    {
        private readonly Action<Action> _subscribe;
        private readonly Action<Action> _unsubscribe;
        private readonly Action _handler;
        private bool _isConnected;

        /// <summary>
        /// 既存サービスの通知を、特定のUI型へ依存せず接続します。
        /// </summary>
        public UiSubscription(Action<Action> subscribe, Action<Action> unsubscribe, Action handler)
        {
            _subscribe = subscribe ?? throw new ArgumentNullException(nameof(subscribe));
            _unsubscribe = unsubscribe ?? throw new ArgumentNullException(nameof(unsubscribe));
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        /// <summary>
        /// 重複購読を防ぎながら通知を開始します。
        /// </summary>
        public void Connect()
        {
            if (!_isConnected)
            {
                _subscribe(_handler);
                _isConnected = true;
            }
        }

        /// <summary>
        /// 画面を再表示する場合も状態を残し、通知だけを解除します。
        /// </summary>
        public void Dispose()
        {
            if (_isConnected)
            {
                _unsubscribe(_handler);
                _isConnected = false;
            }
        }
    }
}
