using System;
using System.Linq;
using UnityEngine;

namespace PranaTactics.Match.Solo.Formation
{
    /// <summary>
    /// ローカル保存と全画面で使用する編成の変更通知を管理します。
    /// </summary>
    public static class SoloFormationService
    {
        private const string k_SaveKey = "PranaTactics.Solo.Formations.v1";
        private static SoloFormationBook s_book;
        private static SoloFormationCatalog s_catalog;

        public static event Action Changed;
        public static SoloFormationCatalog Catalog => s_catalog != null ? s_catalog :
            s_catalog = Resources.Load<SoloFormationCatalog>("UI/SoloFormationCatalog");
        public static SoloFormationBook Book => s_book ??= new SoloFormationBook(
            Catalog != null ? Catalog.Characters.Where(character => character != null && character.CanUsePlayer)
                .Select(character => character.UnitName) :
                throw new InvalidOperationException("SoloFormationCatalogが見つかりません。"), PlayerPrefs.GetString(k_SaveKey, ""));

        /// <summary>
        /// 使用中の編成を切り替えて永続化します。
        /// </summary>
        public static void SelectPreset(int preset)
        {
            Book.SelectPreset(preset);
            Save();
        }

        /// <summary>
        /// 使用中の編成の一人を変更して永続化します。
        /// </summary>
        public static void SetMember(int slot, string character)
        {
            Book.SetMember(slot, character);
            Save();
        }

        /// <summary>
        /// 同じ編成内の二人を交換し、変更を一度だけ保存・通知します。
        /// </summary>
        public static void SwapMembers(int source, int target)
        {
            Book.SwapMembers(source, target);
            if (source == target)
            {
                return;
            }

            Save();
        }

        /// <summary>
        /// 変更を保存した後、表示中の画面へ通知します。
        /// </summary>
        private static void Save()
        {
            PlayerPrefs.SetString(k_SaveKey, Book.ToJson());
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// ドメイン再読み込みを省略する設定でも、前回再生の状態と購読を破棄します。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            s_book = null;
            s_catalog = null;
            Changed = null;
        }
    }
}
