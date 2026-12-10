using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace PranaTactics.Match.Solo.Formation
{
    /// <summary>
    /// プレイヤーを先頭にした重複のない4人編成を、5枠分保持して保存形式へ変換します。
    /// </summary>
    public sealed class SoloFormationBook
    {
        public const int k_PresetCount = 5;
        public const int k_MemberCount = 4;
        private readonly HashSet<string> _available;
        private readonly string[][] _presets = new string[k_PresetCount][];

        public int SelectedPreset { get; private set; }
        public IReadOnlyList<string> Members => GetMembers(SelectedPreset);

        /// <summary>
        /// 利用可能なキャラから初期編成を作り、保存内容を検証して復元します。
        /// </summary>
        public SoloFormationBook(IEnumerable<string> characters, string json = null)
        {
            string[] names = characters?.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToArray()
                ?? throw new ArgumentNullException(nameof(characters));
            if (names.Length < k_MemberCount)
            {
                throw new ArgumentException("編成には4人以上の利用可能なキャラクターが必要です。", nameof(characters));
            }

            _available = new HashSet<string>(names, StringComparer.Ordinal);
            SaveData data = null;
            try
            {
                data = string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<SaveData>(json);
            }
            catch (JsonException)
            {
                data = null;
            }

            for (int preset = 0; preset < k_PresetCount; preset++)
            {
                var restored = new List<string>();
                string[] saved = data?.Version == 1 && data.Presets != null && preset < data.Presets.Length
                    ? data.Presets[preset] : null;
                for (int slot = 0; slot < k_MemberCount; slot++)
                {
                    string candidate = saved != null && slot < saved.Length ? saved[slot] : null;
                    if (candidate == null || !_available.Contains(candidate) || restored.Contains(candidate))
                    {
                        candidate = names.First(name => !restored.Contains(name));
                    }

                    restored.Add(candidate);
                }

                _presets[preset] = restored.ToArray();
            }

            SelectedPreset = data != null && data.SelectedPreset >= 0 && data.SelectedPreset < k_PresetCount
                ? data.SelectedPreset : 0;
        }

        /// <summary>
        /// 指定した保存枠の編成を読み取り専用で取得します。
        /// </summary>
        public IReadOnlyList<string> GetMembers(int preset)
        {
            ValidatePreset(preset);
            return Array.AsReadOnly(_presets[preset]);
        }

        /// <summary>
        /// 出撃とロビー表示に使用する保存枠を切り替えます。
        /// </summary>
        public void SelectPreset(int preset)
        {
            ValidatePreset(preset);
            SelectedPreset = preset;
        }

        /// <summary>
        /// 指定した枠へキャラを配置し、他の枠に登録済みの場合は変更を拒否します。
        /// </summary>
        public void SetMember(int slot, string character)
        {
            if (slot < 0 || slot >= k_MemberCount || character == null || !_available.Contains(character))
            {
                throw new ArgumentOutOfRangeException(nameof(slot), "登録済みのキャラと有効な編成枠が必要です。");
            }

            string[] members = _presets[SelectedPreset];
            int previous = Array.IndexOf(members, character);
            if (previous >= 0 && previous != slot)
            {
                throw new ArgumentException("同じ編成に登録済みのキャラクターは選択できません。", nameof(character));
            }

            members[slot] = character;
        }

        /// <summary>
        /// 同じ保存枠の二人を交換し、人数とキャラクターの一意性を維持します。
        /// </summary>
        public void SwapMembers(int source, int target)
        {
            if (source < 0 || source >= k_MemberCount)
            {
                throw new ArgumentOutOfRangeException(nameof(source));
            }

            if (target < 0 || target >= k_MemberCount)
            {
                throw new ArgumentOutOfRangeException(nameof(target));
            }

            string[] members = _presets[SelectedPreset];
            string character = members[source];
            members[source] = members[target];
            members[target] = character;
        }

        /// <summary>
        /// 全5枠と使用中の枠を一つの保存データへ変換します。
        /// </summary>
        public string ToJson()
        {
            return JsonConvert.SerializeObject(new SaveData { Version = 1, SelectedPreset = SelectedPreset, Presets = _presets });
        }

        /// <summary>
        /// 保存枠の範囲を検証します。
        /// </summary>
        private static void ValidatePreset(int preset)
        {
            if (preset < 0 || preset >= k_PresetCount)
            {
                throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        /// <summary>
        /// 保存形式の版、選択枠と編成メンバーです。
        /// </summary>
        private sealed class SaveData
        {
            public int Version;
            public int SelectedPreset;
            public string[][] Presets;
        }
    }
}
