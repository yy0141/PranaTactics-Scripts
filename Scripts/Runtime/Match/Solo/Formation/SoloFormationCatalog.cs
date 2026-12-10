using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.UI;
using PranaTactics.Unit;

namespace PranaTactics.Match.Solo.Formation
{
    /// <summary>
    /// 編成画面とロビーで共有するキャラクター・ロール画像を保持します。
    /// </summary>
    public sealed class SoloFormationCatalog : ScriptableObject
    {
        [SerializeField]
        private UnitParams[] _characters = Array.Empty<UnitParams>();
        [SerializeField]
        private IconData _roleIcons;

        public IReadOnlyList<UnitParams> Characters => _characters;

        /// <summary>
        /// 内部キャラ名から表示データを取得します。
        /// </summary>
        public UnitParams Find(string character)
        {
            return Array.Find(_characters, data => data != null && data.UnitName == character);
        }

        /// <summary>
        /// ロールの既存アイコンを取得します。
        /// </summary>
        public Sprite GetRoleIcon(UnitParams.CharacterType role)
        {
            return _roleIcons != null ? _roleIcons.GetSprite(role.ToString()) : null;
        }
    }
}
