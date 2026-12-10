namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// フェイズと入力に応じたHUDの表示状態を管理します。
    /// </summary>
    public sealed class GameplayHudPresenter
    {
        public bool IsHidden { get; private set; }
        public int ChangeCount { get; private set; }

        /// <summary>
        /// マクロ終了時に表示を戻し、操作可能な入力だけを適用します。
        /// </summary>
        public void Update(bool isMacro, bool blocksInput, bool togglePressed)
        {
            if (!isMacro)
            {
                SetHidden(false);
            }
            else if (!blocksInput && togglePressed)
            {
                SetHidden(!IsHidden);
            }
        }

        /// <summary>
        /// 画面終了時にも表示状態を復元します。
        /// </summary>
        public void Restore()
        {
            SetHidden(false);
        }

        /// <summary>
        /// 実際に状態が変わった場合だけ変更を記録します。
        /// </summary>
        private void SetHidden(bool hidden)
        {
            if (IsHidden != hidden)
            {
                IsHidden = hidden;
                ChangeCount++;
            }
        }
    }
}
