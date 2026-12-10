using System;
using System.Collections.Generic;

using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens.CharacterProfile
{
    /// <summary>
    /// キャラクターの閲覧状態と装備データの検索を管理します。
    /// </summary>
    public sealed class CharacterProfilePresenter
    {
        private readonly List<UnitParams> _characters = new();
        private readonly Dictionary<string, PranamData> _pranams = new(StringComparer.Ordinal);

        public IReadOnlyList<UnitParams> Characters => _characters;
        public int SelectedIndex { get; private set; }
        public UnitParams Selected => _characters.Count == 0 ? null : _characters[SelectedIndex];

        /// <summary>
        /// 読み込み済みのキャラクターを反映し、選択範囲を補正します。
        /// </summary>
        public void SetCharacters(IEnumerable<UnitParams> characters)
        {
            _characters.Clear();
            if (characters != null)
            {
                _characters.AddRange(characters);
            }

            SelectedIndex = Math.Clamp(SelectedIndex, 0, Math.Max(0, _characters.Count - 1));
        }

        /// <summary>
        /// シーン指定を優先して不足する兵装を登録します。
        /// </summary>
        public void RegisterPranams(IEnumerable<PranamData> pranams)
        {
            if (pranams == null)
            {
                return;
            }

            foreach (PranamData pranam in pranams)
            {
                if (pranam != null && !string.IsNullOrWhiteSpace(pranam.DisplayName) &&
                    !_pranams.ContainsKey(pranam.DisplayName))
                {
                    _pranams.Add(pranam.DisplayName, pranam);
                }
            }
        }

        /// <summary>
        /// 一覧の範囲内へ選択を変更します。
        /// </summary>
        public void Select(int index)
        {
            SelectedIndex = Math.Clamp(index, 0, Math.Max(0, _characters.Count - 1));
        }

        /// <summary>
        /// 装備スロットに対応する登録済み兵装を取得します。
        /// </summary>
        public bool TryGetPranam(int slot, out PranamData pranam)
        {
            pranam = null;
            if (slot < 0 || slot >= 8 || Selected == null ||
                !Selected.TryGetPranamName(slot < 4, slot % 4, out string name) ||
                string.IsNullOrWhiteSpace(name) || string.Equals(name, "NONE", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return _pranams.TryGetValue(name, out pranam);
        }
    }
}
