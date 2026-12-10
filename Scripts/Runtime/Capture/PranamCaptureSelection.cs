#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Pranam;
using PranaTactics.UI.Screens.PranamProfile;
using PranaTactics.Unit;

namespace PranaTactics.Capture
{
    internal enum PranamCaptureSetupAction
    {
        None,
        Apply,
        Close
    }

    /// <summary>
    /// 全兵装とキャラクターの撮影設定を保持し、準備パネルを描画します。
    /// </summary>
    internal sealed class PranamCaptureSelection : IDisposable
    {
        /// <summary>
        /// プロフィールと共通の全兵装カタログです。
        /// </summary>
        private readonly List<PranamData> _weapons = new();

        /// <summary>
        /// シールドや隠密の実演に組み合わせる攻撃兵装です。
        /// </summary>
        private readonly List<PranamData> _attackWeapons = new();

        /// <summary>
        /// 使用できるキャラクターです。
        /// </summary>
        private List<UnitParams> _characters;

        /// <summary>
        /// 準備パネルで選択している装備とキャラクターです。
        /// </summary>
        private int _attackIndex;
        private int _attackerCharacterIndex;
        private int _enemyCharacterIndex;

        /// <summary>
        /// カタログ内で選択している兵装の位置です。
        /// </summary>
        private int _weaponIndex;

        /// <summary>
        /// 検索とスクロールの状態です。
        /// </summary>
        private string _search = string.Empty;
        private Vector2 _weaponScroll;
        private Vector2 _attackScroll;

        /// <summary>
        /// 日本語の兵装名を表示する準備パネル専用のフォントです。
        /// </summary>
        private Font _font;

        public IReadOnlyList<PranamData> Weapons => _weapons;
        public bool IsLoaded { get; private set; }
        public int WeaponIndex
        {
            get => _weaponIndex;
            set => _weaponIndex = Math.Max(0, Math.Min(value, _weapons.Count - 1));
        }
        public float RangeRatio { get; private set; } = 0.7f;
        public float EnemySpeed { get; private set; } = 20.0f;
        public PranamData SelectedWeapon => _weapons[WeaponIndex];
        public string AttackerCharacter => _characters[_attackerCharacterIndex].UnitName;
        public string EnemyCharacter => _characters[_enemyCharacterIndex].UnitName;
        public PranamData AttackerWeapon => IsScutum(SelectedWeapon) || IsAttackWeapon(SelectedWeapon) ||
            SelectedWeapon is DecoyPranamData || SelectedWeapon is EnhancedRadarPranamData ||
            SelectedWeapon is HopperPranamData || SelectedWeapon is AcceleratePranamData
            ? SelectedWeapon : _attackWeapons[_attackIndex];

        public PranamData EnemyWeapon
        {
            get
            {
                if (IsScutum(SelectedWeapon))
                {
                    return _attackWeapons[_attackIndex];
                }
                if (SelectedWeapon is DefencePranamData || IsObscura(SelectedWeapon))
                {
                    return SelectedWeapon;
                }

                if (SelectedWeapon is StealthBreakTrapperPranamData || SelectedWeapon is EnhancedRadarPranamData)
                {
                    return _weapons.Find(IsObscura)
                        ?? throw new InvalidOperationException("オブスクラが兵装カタログにありません。");
                }

                return null;
            }
        }

        /// <summary>
        /// NONEを除く全兵装と、選択可能なキャラクターを読み込みます。
        /// </summary>
        public void Load(PranamProfileRegistry registry, List<UnitParams> characters)
        {
            IsLoaded = false;
            _weapons.Clear();
            _attackWeapons.Clear();
            _characters = null;
            if (registry == null)
            {
                throw new InvalidOperationException("兵装カタログがありません。");
            }

            foreach (PranamData weapon in registry.Weapons)
            {
                if (weapon == null || string.IsNullOrWhiteSpace(weapon.DisplayName) || weapon.DisplayName == "NONE" || _weapons.Contains(weapon))
                {
                    continue;
                }

                _weapons.Add(weapon);
                if (IsAttackWeapon(weapon))
                {
                    _attackWeapons.Add(weapon);
                }
            }

            _characters = characters;
            if (_weapons.Count == 0 || _attackWeapons.Count == 0 || _characters == null || _characters.Count == 0)
            {
                throw new InvalidOperationException("撮影に使用できる兵装またはキャラクターがありません。");
            }

            int bot = _characters.FindIndex(character => character.UnitName == "ボット");
            int attacker = _characters.FindIndex(character => character.UnitName == "影山 朔");
            if (attacker < 0)
            {
                attacker = _characters.FindIndex(character => character.UnitName != "ボット");
            }
            _attackerCharacterIndex = Mathf.Max(0, attacker);
            _enemyCharacterIndex = Mathf.Max(0, bot);
            _attackIndex = Mathf.Max(0, _attackWeapons.FindIndex(weapon => weapon.WeaponAiDefinitionId == AiWeaponIds.Gerade));
            WeaponIndex = _weaponIndex;
            IsLoaded = true;
        }

        /// <summary>
        /// 射程を持つ攻撃兵装か確認します。
        /// </summary>
        public static bool IsAttackWeapon(PranamData weapon)
        {
            return weapon is AttackerPranamData || weapon is ShooterPranamData ||
                weapon is GunnerPranamData || weapon is SniperPranamData;
        }

        /// <summary>
        /// 表示名に依存せず弾道の種別からアルクス系統を判定します。
        /// </summary>
        public static bool IsArcus(PranamData weapon)
        {
            return weapon != null && (weapon.Range == nameof(StealthShooterBehavior) ||
                weapon.Range == nameof(StealthGunnerBehavior) || weapon.Range == nameof(AutomaticStealthGunnerBehavior));
        }

        /// <summary>
        /// 撮影用の隠密演出を持つオブスクラか確認します。
        /// </summary>
        public static bool IsObscura(PranamData weapon)
        {
            return weapon != null && weapon.WeaponAiDefinitionId == AiWeaponIds.Obscura;
        }

        /// <summary>
        /// 攻撃者が防御を実演するスクトゥムか確認します。
        /// </summary>
        public static bool IsScutum(PranamData weapon)
        {
            return weapon is DefencePranamData && weapon.WeaponAiDefinitionId == AiWeaponIds.Scutum;
        }

        /// <summary>
        /// 誘導弾の動作種別からカプターレ系統を判定します。
        /// </summary>
        public static bool IsCaptare(PranamData weapon)
        {
            return weapon != null && (weapon.WeaponAiDefinitionId == AiWeaponIds.Captare ||
                weapon.WeaponAiDefinitionId == AiWeaponIds.SeriesCaptare);
        }

        /// <summary>
        /// 準備パネルを描画し、適用または閉じる操作を返します。
        /// </summary>
        public PranamCaptureSetupAction Draw(bool canInteract, string status)
        {
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Noto Sans CJK JP", "Arial" }, 16);
            }

            Font previousFont = GUI.skin.font;
            try
            {
                GUI.skin.font = _font != null ? _font : previousFont;
                return DrawPanel(canInteract, status);
            }
            finally
            {
                GUI.skin.font = previousFont;
            }
        }

        /// <summary>
        /// 準備パネルの選択項目と操作ボタンを描画します。
        /// </summary>
        private PranamCaptureSetupAction DrawPanel(bool canInteract, string status)
        {
            bool previousEnabled = GUI.enabled;
            GUILayout.BeginArea(new Rect(15.0f, 15.0f, Mathf.Min(1000.0f, Screen.width - 30.0f), Screen.height - 30.0f), GUI.skin.box);
            try
            {
                return DrawPanelContents(canInteract, status);
            }
            finally
            {
                GUI.enabled = previousEnabled;
                GUILayout.EndArea();
            }
        }

        /// <summary>
        /// 読み込み完了後に選択項目を表示し、未完了時は状態だけを表示します。
        /// </summary>
        private PranamCaptureSetupAction DrawPanelContents(bool canInteract, string status)
        {
            PranamCaptureSetupAction action = PranamCaptureSetupAction.None;
            GUILayout.Label("PRANAM CAPTURE | F1 Select weapon | F6 Minimap | V View | F8 Start | F7 Reset");
            GUILayout.Label("WASD: viewed Unit | Mouse: viewed aim | LMB: attacker fires | Map: gameplay map key");
            GUILayout.Label(status);
            if (!IsLoaded)
            {
                return PranamCaptureSetupAction.None;
            }

            GUI.enabled = canInteract;
            if (_characters != null && _characters.Count > 0)
            {
                if (GUILayout.Button("Attacker: " + AttackerCharacter))
                {
                    _attackerCharacterIndex = (_attackerCharacterIndex + 1) % _characters.Count;
                }

                if (GUILayout.Button("Enemy: " + EnemyCharacter))
                {
                    _enemyCharacterIndex = (_enemyCharacterIndex + 1) % _characters.Count;
                }
            }

            if (SelectedWeapon is DecoyPranamData)
            {
                GUILayout.Label("Enemy position: fixed observer position (Decoy has no attack range)");
            }
            else if (SelectedWeapon is EnhancedRadarPranamData)
            {
                GUILayout.Label("Enemy: Obscura active | Look away to compare radar detection with normal visibility");
                GUILayout.Label($"Enemy distance / radar radius: {RangeRatio:0.00}");
                RangeRatio = GUILayout.HorizontalSlider(RangeRatio, 0.1f, 0.95f);
            }
            else if (SelectedWeapon is HopperPranamData)
            {
                GUILayout.Label("Hopper: equipped passive | No manual activation | Prana cost only for enhanced climbs");
            }
            else if (SelectedWeapon is AcceleratePranamData)
            {
                GUILayout.Label("Accelerate: ground movement only | Recovery after effect ends | Weapon switch cancels effect");
            }
            else
            {
                GUILayout.Label($"Enemy distance / attack range: {RangeRatio:0.00}");
                RangeRatio = GUILayout.HorizontalSlider(RangeRatio, 0.1f, 0.95f);
            }
            GUILayout.Label($"Trap approach speed: {EnemySpeed:0.0}");
            EnemySpeed = GUILayout.HorizontalSlider(EnemySpeed, 5.0f, 60.0f);
            GUILayout.Label("Search weapons");
            _search = GUILayout.TextField(_search);
            GUILayout.BeginHorizontal();
            int weaponIndex = WeaponIndex;
            DrawWeaponList(_weapons, ref weaponIndex, ref _weaponScroll, "Profile weapon");
            WeaponIndex = weaponIndex;
            DrawWeaponList(_attackWeapons, ref _attackIndex, ref _attackScroll,
                IsScutum(SelectedWeapon) ? "Enemy attack weapon against Scutum" : "Attacker weapon for shield / stealth / trap");
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Apply selection / Reset", GUILayout.Height(35.0f)))
            {
                action = PranamCaptureSetupAction.Apply;
            }

            if (GUILayout.Button("Close setup [F1]", GUILayout.Height(35.0f)))
            {
                action = PranamCaptureSetupAction.Close;
            }

            return action;
        }

        /// <summary>
        /// 兵装の検索と選択をスクロール一覧に表示します。
        /// </summary>
        private void DrawWeaponList(List<PranamData> weapons, ref int selected, ref Vector2 scroll, string title)
        {
            GUILayout.BeginVertical();
            GUILayout.Label(title);
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = 0; i < weapons.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(_search) && weapons[i].DisplayName.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (GUILayout.Button((selected == i ? "> " : "") + weapons[i].DisplayName, GUILayout.Height(28.0f)))
                {
                    selected = i;
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        /// <summary>
        /// 動的に作成したフォントを解放します。
        /// </summary>
        public void Dispose()
        {
            if (_font != null)
            {
                UnityEngine.Object.Destroy(_font);
                _font = null;
            }
        }
    }
}
#endif
