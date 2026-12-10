using System;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    public readonly struct CharacterLoadoutPresentation
    {
        public UnitParams Character { get; }
        public Sprite RoleIcon { get; }
        public System.Collections.Generic.IReadOnlyList<PranamData> Weapons { get; }

        public CharacterLoadoutPresentation(UnitParams character, Sprite roleIcon, PranamData[] weapons)
        {
            Character = character;
            RoleIcon = roleIcon;
            Weapons = weapons;
        }
    }

    /// <summary>
    /// ソロ用キャラクターの選択保存と装備表示データを管理します。
    /// </summary>
    public sealed class SoloCharacterStatePresenter
    {
        public UnitParams Selected { get; private set; }
        public bool HasSavedSelection => SoloCharacterSelectionContext.HasSelection;
        public string SavedName => SoloCharacterSelectionContext.CharacterName;
        public bool CanStart => Selected != null && HasSavedSelection;

        /// <summary>
        /// 既存の選択コンテキストへキャラクターを保存します。
        /// </summary>
        public void Select(UnitParams character)
        {
            Selected = character;
            SoloCharacterSelectionContext.SetCharacter(character.UnitName);
        }

        /// <summary>
        /// 選択と保存済みの名前を消去します。
        /// </summary>
        public void Clear()
        {
            Selected = null;
            SoloCharacterSelectionContext.Clear();
        }

        /// <summary>
        /// 装備の欠損を許容し、8枠分の表示データを作成します。
        /// </summary>
        public CharacterLoadoutPresentation Present(UnitParams character)
        {
            GameDataRepository repository = GameDataRepository.Instance;
            var weapons = new PranamData[8];
            for (int slot = 0; slot < weapons.Length; slot++)
            {
                if (character != null && repository != null &&
                    character.TryGetPranamName(slot < 4, slot % 4, out string name) &&
                    !string.IsNullOrWhiteSpace(name) && !string.Equals(name, "NONE", StringComparison.OrdinalIgnoreCase))
                {
                    weapons[slot] = repository.GetPranamData(name);
                }
            }

            Sprite roleIcon = character != null && repository != null
                ? repository.GetIconSprite(character.Type.ToString()) : null;
            return new CharacterLoadoutPresentation(character, roleIcon, weapons);
        }
    }
}
