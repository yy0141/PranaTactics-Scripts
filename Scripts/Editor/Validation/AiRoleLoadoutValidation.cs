using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 全キャラクターのロール・装備登録と、ロールを越えた距離別の兵装選択を検証します。
    /// </summary>
    public static class AiRoleLoadoutValidation
    {
        /// <summary>
        /// 実データと近中遠距離の兵装選択を検証します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Validate AI Roles and Loadouts")]
        public static void Run()
        {
            AiDefinitionCatalog catalog = Resources.Load<AiDefinitionCatalog>("AI/AiDefinitionCatalog");
            AiDefinitionRegistry.Configure(catalog);
            ValidateWeaponChoices();
            ValidateCharacterLoadouts();
            Debug.Log("AI ROLE LOADOUT VALIDATION PASSED: character bindings, equipment, mixed-role Macro/Micro choices, costs, visibility.");
        }

        /// <summary>
        /// すべてのキャラクターロールで近接・射撃・狙撃を選択できることを確認します。
        /// </summary>
        public static void ValidateWeaponChoices()
        {
            var selector = new AiWeaponSelector();
            AiWeaponProfile melee = CreateWeapon(AiRoleIds.Attacker, 5.0f, 10.0f);
            AiWeaponProfile shooter = CreateWeapon(AiRoleIds.Shooter, 40.0f, 20.0f);
            AiWeaponProfile gunner = CreateWeapon(AiRoleIds.Gunner, 40.0f, 20.0f);
            AiWeaponProfile sniper = CreateWeapon(AiRoleIds.Sniper, 120.0f, 300.0f);
            MethodInfo planning = typeof(AiWeaponSelector).GetMethod("SelectPlanningWeapon", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(planning != null, "移動計画の兵装選択が見つかりません。");
            foreach (string role in new[]
            {
                AiRoleIds.Attacker, AiRoleIds.Shooter, AiRoleIds.Gunner,
                AiRoleIds.Sniper, AiRoleIds.Supporter, AiRoleIds.AllRounder
            })
            {
                foreach (AiWeaponProfile ranged in new[] { shooter, gunner })
                {
                    var weapons = new[] { melee, ranged, sniper };
                    for (int i = 0; i < weapons.Length; i++)
                    {
                        float distance = new[] { 2.0f, 15.0f, 70.0f }[i];
                        AiWeaponProfile selected = selector.SelectBest(role, weapons, distance, 100.0f, 100.0f, out _);
                        Check(selected == weapons[i], $"{role}: 距離{distance}で適切な兵装が選ばれません。");
                        AiWeaponProfile planned = (AiWeaponProfile)planning.Invoke(selector, new object[]
                        {
                            role, weapons, AiRoleProfile.Create(role), 1.0f, 100.0f, 100.0f, distance
                        });
                        Check(planned == weapons[i], $"{role}: 移動計画が兵装の実射程に対応していません。");
                    }

                    AiWeaponProfile unavailable = selector.SelectBest(role, weapons, 70.0f, 1.0f, 100.0f, out _);
                    Check(unavailable == null, "コスト不足の兵装が選択されました。");
                    var hidden = new AiWeaponSelectionContext(AiContactState.MapTracked, false, true, 1.0f);
                    Check(selector.SelectBest(role, weapons, 70.0f, 100.0f, 100.0f, hidden, out _) == null,
                        "直接視認が必要な兵装を未視認の敵に使用しました。");
                }
            }

            Check(AiRoleResolver.ParseRoleId("All-Rounder") == AiRoleIds.AllRounder, "オールラウンダーの別名を解決できません。");
            Check(AiRoleResolver.ParseRoleId("Supporter") == AiRoleIds.Supporter, "Supporterが汎用ロールに戻っています。");
        }

        /// <summary>
        /// 検証用に、最小射程が重なる実用的な兵装構成を作成します。
        /// </summary>
        private static AiWeaponProfile CreateWeapon(string role, float maximumRange, float damage)
        {
            return new AiWeaponProfile
            {
                IsUsable = true,
                WeaponRoleId = role,
                UseMode = AiWeaponUseMode.Attack,
                VisibilityRequirement = AiVisibilityRequirement.DirectVisible,
                MaximumRange = maximumRange,
                PreferredMinimumFactor = 0.2f,
                PreferredMaximumFactor = 0.75f,
                PranaCost = 2.0f,
                ExpectedDamage = damage
            };
        }

        /// <summary>
        /// 決定済みの各キャラクターのロールと、全装備のAI定義を確認します。
        /// </summary>
        private static void ValidateCharacterLoadouts()
        {
            var weapons = new Dictionary<string, PranamData>();
            foreach (string guid in AssetDatabase.FindAssets("t:PranamData", new[] { "Assets/Datas" }))
            {
                PranamData weapon = AssetDatabase.LoadAssetAtPath<PranamData>(AssetDatabase.GUIDToAssetPath(guid));
                weapons[weapon.DisplayName] = weapon;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:UnitParams", new[] { "Assets/Datas/CharacterAssets" }))
            {
                UnitParams character = AssetDatabase.LoadAssetAtPath<UnitParams>(AssetDatabase.GUIDToAssetPath(guid));
                string expectedRole = AiRoleResolver.ParseRoleId(character.Type.ToString());
                Check(expectedRole != AiRoleIds.GenericSafe, $"{character.UnitName}: ロールの定義がありません。");
                Check(AiDefinitionRegistry.ResolveCharacterRoleId(character.UnitName, string.Empty) == expectedRole,
                    $"{character.UnitName}: 決定済みのロールとAIカタログが一致しません。");
                foreach (bool isMain in new[] { true, false })
                {
                    for (int slot = 0; slot < 4; slot++)
                    {
                        if (!character.TryGetPranamName(isMain, slot, out string name) || name == "NONE")
                        {
                            continue;
                        }

                        Check(weapons.TryGetValue(name, out PranamData weapon), $"{character.UnitName}: {name}のデータがありません。");
                        Check(AiDefinitionRegistry.TryGetWeapon(weapon.WeaponAiDefinitionId, out _),
                            $"{character.UnitName}: {name}のAI定義がありません。");
                    }
                }
            }
        }

        /// <summary>
        /// 検証失敗をバッチ実行にも通知します。
        /// </summary>
        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
