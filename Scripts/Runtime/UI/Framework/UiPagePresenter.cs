using System;
using System.Collections.Generic;

namespace PranaTactics.UI
{
    /// <summary>
    /// 行数固定の一覧のページ位置と表示範囲を管理します。
    /// </summary>
    public sealed class UiPagePresenter<T>
    {
        private readonly int _pageSize;
        private IReadOnlyList<T> _items = Array.Empty<T>();

        public int Offset { get; private set; }
        public IReadOnlyList<T> Items => _items;

        /// <summary>
        /// 画面に用意した表示行数を受け取ります。
        /// </summary>
        public UiPagePresenter(int pageSize)
        {
            if (pageSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(pageSize));
            }

            _pageSize = pageSize;
        }

        /// <summary>
        /// 閲覧位置を維持し、データが減った場合は有効な最終ページへ補正します。
        /// </summary>
        public void Bind(IReadOnlyList<T> items)
        {
            _items = items ?? Array.Empty<T>();
            Step(0);
        }

        /// <summary>
        /// 存在するページの範囲内で一覧を送ります。
        /// </summary>
        /// <param name="direction">
        /// 送るページ数です。正数で次へ、負数で前へ移動します。
        /// </param>
        public void Step(int direction)
        {
            int lastPage = Math.Max(0, (_items.Count - 1) / _pageSize);
            Offset = Math.Clamp(Offset / _pageSize + direction, 0, lastPage) * _pageSize;
        }

        /// <summary>
        /// 表示行に対応するデータを取得します。
        /// </summary>
        public bool TryGetRow(int row, out T item, out int position)
        {
            position = Offset + row;
            if (row < 0 || row >= _pageSize || position >= _items.Count)
            {
                item = default;
                return false;
            }

            item = _items[position];
            return true;
        }

        /// <summary>
        /// 一覧の現在範囲を表示文字列へ変換します。
        /// </summary>
        public string GetRangeLabel(string suffix)
        {
            return _items.Count == 0 ? "—" :
                $"{Offset + 1:00}–{Math.Min(Offset + _pageSize, _items.Count):00} / {_items.Count:00} {suffix}";
        }
    }
}
