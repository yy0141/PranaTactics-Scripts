using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロ選択画面の一覧、装備詳細とタブの表示状態を管理します。
    /// </summary>
    public sealed class SoloCharacterSelectionPresenter
    {
        private readonly List<UnitParams> _characters = new();
        private readonly PranamData[] _weapons = new PranamData[8];
        private GameDataRepository _repository;

        public IReadOnlyList<UnitParams> Characters => _characters;
        public IReadOnlyList<PranamData> Weapons => _weapons;
        public int Tab { get; private set; }
        public bool IsClosing { get; private set; }
        public int MainCount { get; private set; }
        public int SubCount { get; private set; }

        /// <summary>
        /// 読み込み済みデータから一覧を更新します。
        /// </summary>
        public void Initialize(GameDataRepository repository)
        {
            _repository = repository;
            _characters.Clear();
            _characters.AddRange(repository.GetPlayerCharactersData());
        }

        /// <summary>
        /// 表示対象の一覧位置を取得します。
        /// </summary>
        public int IndexOf(UnitParams character)
        {
            return _characters.IndexOf(character);
        }

        /// <summary>
        /// ロール画像を既存データから取得します。
        /// </summary>
        public Sprite GetRoleIcon(UnitParams.CharacterType role)
        {
            return _repository.GetIconSprite(role.ToString());
        }

        /// <summary>
        /// 装備スロットを解決し、表示する装備数を集計します。
        /// </summary>
        public void ReadWeapons(UnitParams character, GameDataRepository repository)
        {
            _repository ??= repository;
            MainCount = 0;
            SubCount = 0;
            for (int slot = 0; slot < _weapons.Length; slot++)
            {
                PranamData weapon = null;
                if (character != null && _repository != null &&
                    character.TryGetPranamName(slot < 4, slot % 4, out string name) &&
                    !string.IsNullOrWhiteSpace(name) && !string.Equals(name, "NONE", StringComparison.OrdinalIgnoreCase))
                {
                    weapon = _repository.GetPranamData(name);
                }

                _weapons[slot] = weapon;
                if (weapon != null)
                {
                    if (slot < 4)
                    {
                        MainCount++;
                    }
                    else
                    {
                        SubCount++;
                    }
                }
            }
        }

        /// <summary>
        /// 存在するタブだけを選択します。
        /// </summary>
        public void SelectTab(int index, int count)
        {
            if (index >= 0 && index < count)
            {
                Tab = index;
            }
        }

        /// <summary>
        /// 画面を再表示できる状態へ戻します。
        /// </summary>
        public void Resume()
        {
            IsClosing = false;
        }

        /// <summary>
        /// 遷移中の操作を停止します。
        /// </summary>
        public void BeginClose()
        {
            IsClosing = true;
        }
    }
}
