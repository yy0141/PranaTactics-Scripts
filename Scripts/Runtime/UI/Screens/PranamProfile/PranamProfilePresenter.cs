using System;
using System.Collections.Generic;

using PranaTactics.Pranam;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 兵装カタログの選択と絞り込みを管理します。
    /// </summary>
    public sealed class PranamProfilePresenter
    {
        private readonly List<PranamData> _catalog;
        private List<PranamData> _visible;

        public IReadOnlyList<PranamData> Visible => _visible;
        public int Count => _catalog.Count;
        public int SelectedIndex { get; private set; }
        public PranamRole ActiveRole { get; private set; } = PranamRole.All;
        public PranamData Selected => _visible.Count == 0 ? null : _visible[SelectedIndex];
        public int SelectedNumber => _catalog.IndexOf(Selected) + 1;

        /// <summary>
        /// 重複と空スロット用データを除き、表示順にカタログを準備します。
        /// </summary>
        public PranamProfilePresenter(IEnumerable<PranamData> weapons, PranamData requested)
        {
            var catalog = new List<PranamData>();
            foreach (PranamData weapon in weapons)
            {
                if (IsBrowsable(weapon) && !catalog.Contains(weapon))
                {
                    catalog.Add(weapon);
                }
            }

            if (IsBrowsable(requested) && !catalog.Contains(requested))
            {
                catalog.Add(requested);
            }

            _catalog = PranamProfileCatalog.Order(catalog);
            ApplyFilter(requested);
        }

        /// <summary>
        /// 有効な行だけを選択します。
        /// </summary>
        public bool SelectRow(int row)
        {
            if (row < 0 || row >= _visible.Count)
            {
                return false;
            }

            SelectedIndex = row;
            return true;
        }

        /// <summary>
        /// 同じロールの再選択で全表示へ戻し、既存の選択を可能な限り維持します。
        /// </summary>
        public bool SelectRole(PranamRole role)
        {
            if (role < PranamRole.Attacker || role > PranamRole.Option)
            {
                return false;
            }

            PranamData selected = Selected;
            ActiveRole = ActiveRole == role ? PranamRole.All : role;
            ApplyFilter(selected);
            return true;
        }

        /// <summary>
        /// カタログからロールに該当する兵装を取り出します。
        /// </summary>
        private void ApplyFilter(PranamData preferred)
        {
            _visible = PranamProfileCatalog.Filter(_catalog, ActiveRole);
            SelectedIndex = Math.Max(0, _visible.IndexOf(preferred));
        }

        /// <summary>
        /// 表示名のないデータと空スロットを除外します。
        /// </summary>
        private static bool IsBrowsable(PranamData weapon)
        {
            return weapon != null && !string.IsNullOrWhiteSpace(weapon.DisplayName) &&
                !string.Equals(weapon.DisplayName, "NONE", StringComparison.OrdinalIgnoreCase);
        }
    }
}
