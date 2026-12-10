#if UNITY_EDITOR || PV_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Core;
using PranaTactics.Pranam;
using PranaTactics.Unit;
using PranaTactics.Unit.Networking;

namespace PranaTactics.Promo
{
    /// <summary>
    /// 演者ごとの撮影装備を検証し、キャラクターアセットを変更せずにUnitへ適用します。
    /// </summary>
    internal sealed class PvUnitFactory : IUnitFactory
    {
        private readonly GameDataRepository _repository;
        private readonly IReadOnlyList<PvActorDefinition> _actors;
        private readonly Dictionary<string, List<List<PranamData>>> _loadouts = new();

        /// <summary>
        /// 未指定側は通常装備を維持し、指定された撮影装備を生成前に解決します。
        /// </summary>
        public PvUnitFactory(GameDataRepository repository, IReadOnlyList<PvActorDefinition> actors)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _actors = actors ?? throw new ArgumentNullException(nameof(actors));
            foreach (PvActorDefinition actor in actors)
            {
                List<List<PranamData>> loadout = repository.GetPranams(actor.Character);
                loadout[0] = ResolveSlots(actor.Id, actor.MainPranams, loadout[0]);
                loadout[1] = ResolveSlots(actor.Id, actor.SubPranams, loadout[1]);
                _loadouts.Add(actor.Id, loadout);
            }
        }

        /// <summary>
        /// 生成時と同じ装備一覧を検証側へ渡します。
        /// </summary>
        public IReadOnlyList<PranamData> GetSlots(string actorId, bool isMain)
        {
            return _loadouts[actorId][isMain ? 0 : 1];
        }

        /// <summary>
        /// JSONに指定された兵装名をデータへ変換します。
        /// </summary>
        private List<PranamData> ResolveSlots(string actorId, string[] names, List<PranamData> fallback)
        {
            if (names == null)
            {
                return fallback;
            }
            if (names.Length == 0 || names.Length > 4)
            {
                throw new ArgumentException($"{actorId}: 撮影装備は1～4スロットで指定してください。");
            }
            var result = new List<PranamData>(names.Length);
            foreach (string name in names)
            {
                PranamData pranam = _repository.GetPranamData(name);
                if (pranam == null)
                {
                    throw new ArgumentException($"{actorId}: 撮影装備 '{name}' が存在しません。");
                }
                result.Add(pranam);
            }
            return result;
        }

        /// <summary>
        /// 兵装初期化前に演者専用装備を設定し、通常のUnit初期化へ渡します。
        /// </summary>
        public UnitBehavior Create(UnitInitializeData data)
        {
            if (data == null || data.OwnerId < 0 || data.OwnerId >= _actors.Count)
            {
                throw new ArgumentException("生成対象の演者IDが無効です。", nameof(data));
            }
            PvActorDefinition actor = _actors[data.OwnerId];
            UnitParams character = _repository.GetCharacterData(data.CharacterName);
            if (character == null || character.UnitPrefab == null || actor.Character != data.CharacterName)
            {
                throw new InvalidOperationException($"{actor.Id}: 撮影用キャラクターのPrefabを取得できません。");
            }
            GameObject instance = UnityEngine.Object.Instantiate(character.UnitPrefab);
            try
            {
                UnitBehavior unit = instance.GetComponent<UnitBehavior>();
                if (unit == null)
                {
                    throw new MissingComponentException($"{actor.Id}: UnitBehaviorがありません。");
                }
                UnitPranamLoadout loadout = instance.GetComponent<UnitPranamLoadout>();
                if (loadout == null)
                {
                    loadout = instance.AddComponent<UnitPranamLoadout>();
                }
                loadout.ConfigureSlots(GetSlots(actor.Id, true), GetSlots(actor.Id, false));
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
