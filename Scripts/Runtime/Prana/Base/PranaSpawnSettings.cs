using System;
using UnityEngine;

using PranaTactics.Pranam;

namespace PranaTactics.Prana
{
    /// <summary>
    /// Pranaが参照する固定設定から、通信する発射時の性能を確定します。
    /// </summary>
    internal static class PranaSpawnSettings
    {
        /// <summary>
        /// 生成情報を複製し、兵装種別の性能と分割数を適用します。
        /// </summary>
        /// <remarks>
        /// 近接の攻撃距離は、対象検出で使用したワールド距離があれば引き継ぎます。
        /// モデルの拡大率を含む検出距離を、定義のローカル寸法で上書きしません。
        /// </remarks>
        /// <param name="data">
        /// Prefabに登録された固定設定です。共有アセット自体は変更しません。
        /// </param>
        /// <param name="generation">
        /// 所有者、対象、位置など発射ごとに決まる情報です。
        /// </param>
        /// <param name="attackDivisionCount">
        /// 射出弾の威力を分配する弾数です。
        /// </param>
        /// <param name="cellSpacing">
        /// 同列で隣接するボードセルの中心間距離です。
        /// </param>
        /// <param name="weaponPowerMultiplier">
        /// 発動者の兵装攻撃力とシールド防御力に共通の倍率です。
        /// </param>
        public static PranamContext CreateSnapshot(
            PranamData data,
            PranamContext generation,
            int attackDivisionCount,
            float cellSpacing = 1.0f,
            float weaponPowerMultiplier = 1.0f)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (generation == null)
            {
                throw new ArgumentNullException(nameof(generation));
            }

            if (attackDivisionCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attackDivisionCount));
            }

            PranamContext snapshot = generation.CreateSnapshot();
            snapshot.SoundProfileId = data.SoundProfile != null
                ? data.SoundProfile.SoundId
                : string.Empty;

            switch (data)
            {
                case AttackerPranamData attacker:
                    snapshot.Attack = attacker.AttackPower * weaponPowerMultiplier;
                    snapshot.MeleeRange = generation.MeleeRange > 0.0f &&
                        !float.IsNaN(generation.MeleeRange) && !float.IsInfinity(generation.MeleeRange)
                        ? generation.MeleeRange
                        : attacker.Diameter * cellSpacing;
                    snapshot.MeleeCellSpacing = generation.MeleeCellSpacing > 0.0f &&
                        !float.IsNaN(generation.MeleeCellSpacing) && !float.IsInfinity(generation.MeleeCellSpacing)
                        ? generation.MeleeCellSpacing : cellSpacing;
                    snapshot.MeleeStartDistance = generation.MeleeStartDistance > 0.0f &&
                        !float.IsNaN(generation.MeleeStartDistance) && !float.IsInfinity(generation.MeleeStartDistance)
                        ? generation.MeleeStartDistance : snapshot.MeleeRange;
                    snapshot.MeleeDuration = generation.MeleeDuration > 0.0f &&
                        !float.IsNaN(generation.MeleeDuration) && !float.IsInfinity(generation.MeleeDuration)
                        ? generation.MeleeDuration : attacker.SwingDuration;
                    break;

                case GunnerPranamData gunner:
                    snapshot.Attack = Mathf.Max(0.0f, gunner.AttackPower) * weaponPowerMultiplier;
                    snapshot.Speed = Mathf.Max(0.0f, gunner.BulletSpeed);
                    snapshot.SpreadAngle = Mathf.Max(0.0f, gunner.SpreadAngle);
                    snapshot.Explosion = gunner.Explosion != null && gunner.Explosion.Enabled
                        ? gunner.Explosion.CreateSnapshot()
                        : null;
                    break;

                case ShooterPranamData shooter:
                    snapshot.Attack = Mathf.Max(0.0f, shooter.AttackPower / attackDivisionCount) * weaponPowerMultiplier;
                    snapshot.Speed = Mathf.Max(0.0f, shooter.BulletSpeed);
                    snapshot.SpreadAngle = Mathf.Max(0.0f, shooter.SpreadAngle);
                    snapshot.Explosion = shooter.Explosion != null && shooter.Explosion.Enabled
                        ? shooter.Explosion.CreateSnapshot()
                        : null;
                    break;

                case SniperPranamData sniper:
                    snapshot.Attack = Mathf.Max(0.0f, sniper.AttackPower) * weaponPowerMultiplier;
                    snapshot.BulletDurability = sniper.BulletDurability * weaponPowerMultiplier;
                    snapshot.Speed = Mathf.Max(0.0f, sniper.BulletSpeed);
                    break;

                case DefencePranamData shield:
                    snapshot.Defense = Mathf.Max(0.0f, shield.DefensePower) * weaponPowerMultiplier;
                    break;

                default:
                    throw new ArgumentException("生成性能に対応していない兵装設定です。", nameof(data));
            }

            if (data is IHitSlowdownPranamData hitSlowdown)
            {
                snapshot.ConfigureHitSlowdown(hitSlowdown);
            }

            return snapshot;
        }
    }
}
