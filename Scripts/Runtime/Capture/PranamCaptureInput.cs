#if UNITY_EDITOR || PRANAM_CAPTURE
using UnityEngine;

using PranaTactics.Controls;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 撮影パネル中の入力を止め、視点とは独立してプレイヤー操作を攻撃者へ渡します。
    /// </summary>
    internal sealed class PranamCaptureInput : IUnitInput
    {
        /// <summary>
        /// 通常の照準、攻撃、歩行・停止入力です。
        /// </summary>
        private readonly PlayerUnitInput _player = new PlayerUnitInput();

        public bool IsBlocked { get; set; }
        public bool IsTrap { get; set; }
        public bool IsEnemyView { get; set; }
        public bool IsPlanning { get; set; }
        public bool IsDefending { get; set; }

        public UnitInputState CurrentState
        {
            get
            {
                if (IsBlocked || !Application.isFocused)
                {
                    return UnitInputState.CreateDefault();
                }

                UnitInputState state = _player.CurrentState;
                state.ShouldToggleSettingsMenu = false;
                state.ShouldToggleMapCamera = false;
                state.IsMapHeld = false;
                state.SelectedSlotNumber = UnitInputState.NoSlotSelected;
                if (!IsPlanning)
                {
                    state.MouseScrollDelta = 0.0f;
                }
                state.SecondaryAxis = new Vector2(
                    (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0),
                    (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0));
                if (IsEnemyView)
                {
                    state.PrimaryAxis = Vector2.zero;
                    state.SecondaryAxis = Vector2.zero;
                    state.ShouldSwitchPerspective = false;
                }
                if (IsTrap)
                {
                    state.IsPrimaryPressed = false;
                    state.IsPrimaryHeld = false;
                    state.IsSecondaryPressed = false;
                    state.IsSecondaryHeld = false;
                }
                if (IsDefending)
                {
                    state.IsPrimaryPressed = true;
                    state.IsPrimaryHeld = true;
                }

                return state;
            }
        }
    }
}
#endif
