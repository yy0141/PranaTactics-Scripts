using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// HUDを操作対象とカメラの既存サービスへ接続します。
    /// </summary>
    public sealed class HudPresentationService
    {
        private readonly UnityEngine.Object _context;

        /// <summary>
        /// 既存の警告ログの表示先を受け取ります。
        /// </summary>
        public HudPresentationService(UnityEngine.Object context)
        {
            _context = context;
        }

        /// <summary>
        /// 現在の操作対象のHP表示データを取得します。
        /// </summary>
        public bool TryReadHealth(out UnitBehavior unit, out float rate)
        {
            unit = UnitManager.Instance != null ? UnitManager.Instance.LocalUnit : null;
            UnitStatus status = unit != null ? unit.GetUnitStatus() : null;
            rate = status != null && status.MaxHealth > 0.0f
                ? Mathf.Clamp01(status.CurrentHealth / status.MaxHealth) : 0.0f;
            return status != null;
        }

        /// <summary>
        /// ミニマップ用カメラオブジェクトの表示状態を変更します。
        /// </summary>
        /// <param name="isActive">
        /// カメラを有効にする場合は<c>true</c>です。
        /// </param>
        public void SetMapCameraActive(bool isActive)
        {
            BoardManager boardManager = BoardManager.Instance;

            if (boardManager == null)
            {
                Debug.LogWarning(
                    $"{nameof(HUDManager)}: " + $"{nameof(BoardManager)}が存在しないため、" +
                    "マップカメラを切り替えられません。",
                    _context);

                return;
            }

            GameObject mapCameraObject = boardManager.GetMinimapCameraObject();

            if (mapCameraObject == null)
            {
                Debug.LogWarning($"{nameof(HUDManager)}: " + "ミニマップカメラのオブジェクトを取得できません。", _context);

                return;
            }

            if (mapCameraObject.activeSelf != isActive)
            {
                mapCameraObject.SetActive(isActive);
            }
        }

        /// <summary>
        /// 現在のフェーズに対応するユニットカメラを切り替えます。
        /// </summary>
        /// <param name="enable">
        /// ユニットカメラを有効にする場合は<c>true</c>です。
        /// </param>
        public void SwitchCurrentUnitCamera(bool enable)
        {
            MatchPhaseManager phaseManager = MatchPhaseManager.Instance;
            UnitManager unitManager = UnitManager.Instance;

            if (phaseManager == null || unitManager == null)
            {
                return;
            }

            switch (phaseManager.CurrentPhase)
            {
                case MatchPhase.Macro:
                    unitManager.LocalMacroUnitBehavior?.SwitchCamera(enable);
                    break;
                case MatchPhase.Micro:
                case MatchPhase.MicroTransition:
                case MatchPhase.MacroTransition:
                    unitManager.LocalMicroUnitBehavior?.SwitchCamera(enable);
                    break;
            }

            unitManager.LocalTacticalMapUnitBehavior?.SwitchCamera(enable);
        }

    }
}
