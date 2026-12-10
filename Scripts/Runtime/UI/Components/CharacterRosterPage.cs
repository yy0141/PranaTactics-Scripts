namespace PranaTactics.UI
{
    /// <summary>
    /// キャラクター総数と表示枠数から、一覧のページと循環先を求めます。
    /// </summary>
    public static class CharacterRosterPage
    {
        /// <summary>
        /// 指定キャラクターが含まれるページの先頭インデックスを取得します。
        /// </summary>
        public static int GetStartIndex(int selectedIndex, int slotsPerPage)
        {
            int slotCount = System.Math.Max(1, slotsPerPage);
            return System.Math.Max(0, selectedIndex) / slotCount * slotCount;
        }

        /// <summary>
        /// 全キャラクターの範囲で前後の選択先を循環させ、空の一覧では未選択を返します。
        /// </summary>
        public static int GetRelativeIndex(int selectedIndex, int direction, int characterCount)
        {
            if (characterCount <= 0)
            {
                return -1;
            }

            long nextIndex = (long)selectedIndex + direction;
            return (int)((nextIndex % characterCount + characterCount) % characterCount);
        }
    }
}
