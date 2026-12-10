using System;
using System.Collections.Generic;

namespace PranaTactics.UI
{
    /// <summary>
    /// 複数画面が同じ対象を停止する場合に、最後の利用者が閉じるまで停止を維持します。
    /// </summary>
    public sealed class UiSuspensionRegistry<T> where T : class
    {
        private readonly Dictionary<T, int> _owners = new();
        private readonly Func<T, bool> _isEnabled;
        private readonly Action<T, bool> _setEnabled;

        /// <summary>
        /// 描画方式に依存しない有効状態の取得・変更を受け取ります。
        /// </summary>
        public UiSuspensionRegistry(Func<T, bool> isEnabled, Action<T, bool> setEnabled)
        {
            _isEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
            _setEnabled = setEnabled ?? throw new ArgumentNullException(nameof(setEnabled));
        }

        /// <summary>
        /// 元から無効な対象は変更せず、共有中の停止は所有数を増やします。
        /// </summary>
        public bool Acquire(T target)
        {
            if (target == null)
            {
                return false;
            }

            if (_owners.TryGetValue(target, out int count))
            {
                _owners[target] = count + 1;
                return true;
            }

            if (!_isEnabled(target))
            {
                return false;
            }

            _owners.Add(target, 1);
            _setEnabled(target, false);
            return true;
        }

        /// <summary>
        /// 最後の所有者が解除した対象だけを復元します。
        /// </summary>
        public bool Release(T target)
        {
            if (target == null || !_owners.TryGetValue(target, out int count))
            {
                return false;
            }

            if (count > 1)
            {
                _owners[target] = count - 1;
                return false;
            }

            _owners.Remove(target);
            _setEnabled(target, true);
            return true;
        }
    }
}
