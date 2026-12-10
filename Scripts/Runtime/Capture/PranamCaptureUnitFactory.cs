#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.Pranam;
using PranaTactics.Unit;
using PranaTactics.Unit.Networking;

namespace PranaTactics.Capture
{
    /// <summary>
    /// キャラクターと兵装を独立して選べる撮影用Unitを生成します。
    /// </summary>
    internal sealed class PranamCaptureUnitFactory : IUnitFactory
    {
        /// <summary>
        /// プレイヤーに持たせる撮影用の攻撃兵装です。
        /// </summary>
        private readonly PranamData _attackerWeapon;

        /// <summary>
        /// 敵が実演する防御または隠密兵装です。
        /// </summary>
        private readonly PranamData _enemyWeapon;

        /// <summary>
        /// 今回の試行に使用する装備を固定します。
        /// </summary>
        public PranamCaptureUnitFactory(PranamData attackerWeapon, PranamData enemyWeapon)
        {
            _attackerWeapon = attackerWeapon;
            _enemyWeapon = enemyWeapon;
        }

        /// <summary>
        /// 通常のUnit初期化へ、アセットから独立した装備を渡します。
        /// </summary>
        public UnitBehavior Create(UnitInitializeData data)
        {
            UnitParams character = GameDataRepository.Instance.GetCharacterData(data.CharacterName);
            if (character == null || character.UnitPrefab == null)
            {
                throw new InvalidOperationException("撮影用キャラクターのPrefabがありません。");
            }

            GameObject instance = UnityEngine.Object.Instantiate(character.UnitPrefab);
            try
            {
                UnitPranamLoadout loadout = instance.GetComponent<UnitPranamLoadout>();
                if (loadout == null)
                {
                    loadout = instance.AddComponent<UnitPranamLoadout>();
                }
                loadout.Configure(data.OwnerId == 0 ? _attackerWeapon : _enemyWeapon, null);
                UnitBehavior unit = instance.GetComponent<UnitBehavior>();
                if (unit == null)
                {
                    throw new MissingComponentException("撮影用PrefabにUnitBehaviorがありません。");
                }

                unit.Instantiate(data);
                return unit;
            }
            catch
            {
                UnityEngine.Object.Destroy(instance);
                throw;
            }
        }
    }
}
#endif
