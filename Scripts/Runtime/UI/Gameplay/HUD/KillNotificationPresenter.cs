using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.Match;
using PranaTactics.Match.Results;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    public readonly struct KillNotificationPresentation
    {
        public Sprite AttackerIcon { get; }
        public Sprite VictimIcon { get; }
        public int AttackerTeam { get; }
        public int VictimTeam { get; }
        public Sprite WeaponIcon { get; }
        public string WeaponName { get; }

        public KillNotificationPresentation(Sprite attackerIcon, Sprite victimIcon, int attackerTeam,
            int victimTeam, Sprite weaponIcon, string weaponName)
        {
            AttackerIcon = attackerIcon;
            VictimIcon = victimIcon;
            AttackerTeam = attackerTeam;
            VictimTeam = victimTeam;
            WeaponIcon = weaponIcon;
            WeaponName = weaponName;
        }
    }

    /// <summary>
    /// 累積戦績から新しい撃破通知を選び、キャラクターと兵装の表示データを解決します。
    /// </summary>
    public sealed class KillNotificationPresenter
    {
        private readonly Func<UnitParams[]> _readCharacters;
        private readonly Func<bool> _hasRows;
        private readonly Func<KillNotificationPresentation, bool> _show;
        private readonly Action _clear;
        private readonly HashSet<int> _notifiedPlayers = new();
        private readonly Dictionary<int, UnitBattleRecord> _records = new();
        private MatchManager _match;
        private float _nextRefreshAt;

        /// <summary>
        /// 既存のキャラクター設定と描画先を受け取ります。
        /// </summary>
        public KillNotificationPresenter(Func<UnitParams[]> readCharacters, Func<bool> hasRows,
            Func<KillNotificationPresentation, bool> show, Action clear)
        {
            _readCharacters = readCharacters ?? throw new ArgumentNullException(nameof(readCharacters));
            _hasRows = hasRows ?? throw new ArgumentNullException(nameof(hasRows));
            _show = show ?? throw new ArgumentNullException(nameof(show));
            _clear = clear ?? throw new ArgumentNullException(nameof(clear));
        }

        /// <summary>
        /// 最新記録を低頻度で取得し、同じUnitの撃破通知を一度だけ表示します。
        /// </summary>
        public void Refresh(float time)
        {
            if (time < _nextRefreshAt)
            {
                return;
            }

            _nextRefreshAt = time + 0.25f;
            MatchManager match = MatchManager.Instance;
            if (_match != match)
            {
                _match = match;
                _notifiedPlayers.Clear();
                _records.Clear();
                _clear();
            }

            if (match == null)
            {
                return;
            }

            foreach (UnitBattleRecord record in match.GetBattleRecords())
            {
                _records[record.PlayerId] = record;
            }

            foreach (UnitBattleRecord victim in _records.Values)
            {
                if (!victim.IsAlive && victim.DefeatedBy >= 0 && !_notifiedPlayers.Contains(victim.PlayerId) &&
                    _records.TryGetValue(victim.DefeatedBy, out UnitBattleRecord attacker) && TryShow(attacker, victim))
                {
                    _notifiedPlayers.Add(victim.PlayerId);
                }
            }
        }

        /// <summary>
        /// 必要な設定が到着した通知だけを表示します。
        /// </summary>
        private bool TryShow(UnitBattleRecord attacker, UnitBattleRecord victim)
        {
            if (!_hasRows())
            {
                return false;
            }

            UnitParams attackerCharacter = FindCharacter(attacker.CharacterName);
            UnitParams victimCharacter = FindCharacter(victim.CharacterName);
            PranamData weapon = FindWeapon(attackerCharacter, victim);
            if (attackerCharacter == null || victimCharacter == null ||
                (victim.FatalPranamSlot >= 0 && weapon == null))
            {
                return false;
            }

            return _show(new KillNotificationPresentation(GetCharacterSprite(attackerCharacter), GetCharacterSprite(victimCharacter),
                attacker.TeamId, victim.TeamId, weapon != null ? weapon.Icon : null, weapon != null ? weapon.DisplayName : "撃破"));
        }

        /// <summary>
        /// 撃破後にモデルが破棄されても参照可能なキャラクター設定を取得します。
        /// </summary>
        private UnitParams FindCharacter(string characterName)
        {
            if (string.IsNullOrEmpty(characterName))
            {
                return null;
            }

            GameDataRepository repository = GameDataRepository.Instance;
            if (repository != null)
            {
                return repository.GetCharacterData(characterName);
            }

            foreach (UnitParams character in _readCharacters())
            {
                if (character != null && character.UnitName == characterName)
                {
                    return character;
                }
            }

            return null;
        }

        /// <summary>
        /// ゲーム用画像を優先し、未設定の場合はポートレート画像を取得します。
        /// </summary>
        private static Sprite GetCharacterSprite(UnitParams character)
        {
            return character.GameplaySprite != null ? character.GameplaySprite : character.PortraitSprite;
        }

        /// <summary>
        /// 現在の選択兵装ではなく、致死攻撃の発射スロットから兵装を取得します。
        /// </summary>
        private static PranamData FindWeapon(UnitParams character, UnitBattleRecord victim)
        {
            GameDataRepository repository = GameDataRepository.Instance;
            if (repository == null || character == null || victim.FatalPranamSlot < 0)
            {
                return null;
            }

            List<List<PranamData>> weapons = repository.GetPranams(character.UnitName);
            int side = victim.FatalPranamIsMain ? 0 : 1;
            if (weapons == null || side >= weapons.Count || weapons[side] == null ||
                victim.FatalPranamSlot >= weapons[side].Count)
            {
                return null;
            }

            return weapons[side][victim.FatalPranamSlot];
        }

    }
}
