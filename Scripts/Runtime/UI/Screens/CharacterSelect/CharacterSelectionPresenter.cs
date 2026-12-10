using System;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロとオンラインで共通のキャラクター選択・確定状態を管理します。
    /// </summary>
    public sealed class CharacterSelectionPresenter
    {
        public bool IsSelected { get; private set; }
        public bool IsReady { get; private set; }
        public bool CanSelect => !IsReady;

        public event Action<bool> SelectionChanged;
        public event Action<bool> ReadyChanged;

        /// <summary>
        /// 選択の解除時は確定状態も解除し、元の順序で通知します。
        /// </summary>
        public void SetSelected(bool selected)
        {
            if (IsSelected == selected)
            {
                return;
            }

            IsSelected = selected;
            if (!selected && IsReady)
            {
                SetReady(false, false);
            }

            SelectionChanged?.Invoke(selected);
        }

        /// <summary>
        /// 出撃可能な選択だけを確定し、重複通知を防ぎます。
        /// </summary>
        public bool SetReady(bool ready, bool canStart)
        {
            if (ready && !canStart)
            {
                return false;
            }

            if (IsReady != ready)
            {
                IsReady = ready;
                ReadyChanged?.Invoke(ready);
            }

            return true;
        }
    }
}
