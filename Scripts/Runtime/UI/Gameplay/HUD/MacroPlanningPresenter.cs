using PranaTactics.AI.Solo;
using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// マクロ画面の表示判断と確認操作を既存ゲームサービスへ接続します。
    /// </summary>
    public sealed class MacroPlanningPresenter
    {
        private MacroPlanningSession _confirmationSession;
        private readonly SoloAiDirector _aiDirector;
        private bool _isResetConfirmation;
        private int _pendingTargetPlayerId = -1;

        public int PendingTargetPlayerId => _pendingTargetPlayerId;
        public int TargetConfirmationCount { get; private set; }
        public bool IsConfirmationOpen => _confirmationSession != null;
        public bool IsVisible { get; private set; }
        public string ConfirmationText { get; private set; }
        public string AcceptLabel { get; private set; }
        public string StatusText { get; private set; }
        public string RoutePreviewText { get; private set; }

        /// <summary>
        /// ターゲットと観測情報の取得元を受け取ります。
        /// </summary>
        public MacroPlanningPresenter(SoloAiDirector aiDirector)
        {
            _aiDirector = aiDirector;
        }

        public bool CanAcceptConfirmation
        {
            get
            {
                MacroUnitBehavior macro = UnitManager.Instance?.LocalUnit?.GetMacroUnitBehavior();

                if (_pendingTargetPlayerId >= 0)
                {
                    return IsConfirmationOpen && _aiDirector != null && _confirmationSession == MatchPhaseManager.Instance?.MacroPlanning &&
                        !_confirmationSession.IsLocalConfirmed &&
                        _aiDirector.TryGetMacroTarget(_pendingTargetPlayerId, out UnitBehavior target);
                }

                return IsConfirmationOpen && macro != null &&
                    (_isResetConfirmation ? macro.CanResetPath : macro.CanEditPath);
            }
        }

        public void OpenConfirmation(bool isReset)
        {
            MacroPlanningSession session = MatchPhaseManager.Instance?.MacroPlanning;

            if (session == null || session.IsLocalConfirmed)
            {
                return;
            }

            _pendingTargetPlayerId = -1;
            _confirmationSession = session;
            _isResetConfirmation = isReset;
            session.IsPlanningConfirmationOpen = true;
            ConfirmationText = isReset
                ? "移動経路をすべて削除して\n最初の位置に戻りますか？"
                : "この移動経路で決定しますか？\n決定後は経路を変更できません。";
            AcceptLabel = isReset ? "リセットする" : "決定する";
        }

        /// <summary>
        /// 右クリックした敵のターゲット指定を確認します。経路の変更は確定後に行います。
        /// </summary>
        public void OpenTargetConfirmation(UnitBehavior target)
        {
            MacroPlanningSession session = MatchPhaseManager.Instance?.MacroPlanning;
            if (_aiDirector == null || target == null || session == null || session.IsLocalConfirmed || IsConfirmationOpen ||
                !_aiDirector.TryGetMacroTarget(target.PlayerId, out UnitBehavior visibleTarget))
            {
                return;
            }

            _confirmationSession = session;
            _pendingTargetPlayerId = visibleTarget.PlayerId;
            _isResetConfirmation = false;
            session.IsPlanningConfirmationOpen = true;
            ConfirmationText = $"敵 {_pendingTargetPlayerId} をターゲットに指定しますか？";
            AcceptLabel = "決定する";
        }

        public void AcceptConfirmation()
        {
            if (!CanAcceptConfirmation)
            {
                return;
            }

            if (_pendingTargetPlayerId >= 0)
            {
                int targetPlayerId = _pendingTargetPlayerId;
                CloseConfirmation();
                if (_aiDirector.TryOrderMacroTarget(targetPlayerId))
                {
                    TargetConfirmationCount++;
                }
                    return;
            }

            if (_isResetConfirmation)
            {
                UnitManager.Instance.LocalUnit.GetMacroUnitBehavior().ResetPath();
            }
            else
            {
                _confirmationSession.Confirm();
            }

            CloseConfirmation();
        }

        public void CloseConfirmation()
        {
            if (_confirmationSession != null)
            {
                UnitManager.Instance?.LocalUnit?.GetMacroUnitBehavior()?.BlockPlanningInputForCurrentFrame();
                _confirmationSession.IsPlanningConfirmationOpen = false;
                _confirmationSession = null;
            }

            _pendingTargetPlayerId = -1;
        }

        public void Refresh()
        {
            MatchPhaseManager manager = MatchPhaseManager.Instance;
            bool isVisible = manager != null && manager.CurrentPhase == MatchPhase.Macro &&
                manager.MacroPlanning != null;

            IsVisible = isVisible;

            if (IsConfirmationOpen && (!isVisible || manager.MacroPlanning != _confirmationSession ||
                manager.MacroPlanning.IsLocalConfirmed ||
                (_pendingTargetPlayerId >= 0 && (_aiDirector == null || !_aiDirector.TryGetMacroTarget(
                    _pendingTargetPlayerId, out UnitBehavior pendingTarget)))))
            {
                CloseConfirmation();
            }

            if (isVisible)
            {
                if (UnitManager.Instance?.IsAiSpectatorMode == true)
                {
                    StatusText = "AIが移動経路を計画しています";
                    RoutePreviewText = "右クリックで味方AIの視点切り替え";
                    return;
                }

                StatusText = manager.MacroPlanning.IsLocalConfirmed
                    ? "決定済み：他のプレイヤー・AIを待っています"
                    : "移動経路を選んで決定してください";
            }

            if (isVisible)
            {
                MacroUnitBehavior macro = UnitManager.Instance?.LocalUnit?.GetMacroUnitBehavior();

                RoutePreviewText = macro != null && !string.IsNullOrEmpty(macro.RoutePreviewStatus)
                    ? macro.RoutePreviewStatus
                    : "マスに重ねて経路を確認・クリックで追加";
                if (!manager.MacroPlanning.IsLocalConfirmed)
                {
                    string targetStatus = _aiDirector != null ? _aiDirector.TargetOrderStatus : string.Empty;
                    RoutePreviewText += "\n" + (string.IsNullOrEmpty(targetStatus)
                        ? "敵のマスを右クリックでAI目標指定"
                        : targetStatus);
                }
            }
        }
        /// <summary>
        /// 生存し、観測できる敵だけをターゲット表示対象として取得します。
        /// </summary>
        private UnitBehavior GetVisibleTarget(int targetId, UnitManager units)
        {
            if (units.TryGetUnit(targetId, out UnitBehavior candidate) && candidate != null &&
                candidate.GetUnitStatus() != null && candidate.GetUnitStatus().IsAlive &&
                _aiDirector.WorldState.GetContactState(
                    units.GetTeamId(units.LocalPlayerId), targetId) >= AiContactState.MapTracked)
            {
                return candidate;
            }

            return null;
        }

        /// <summary>
        /// 現在のフェイズと観測情報から描画対象を取得します。
        /// </summary>
        public void GetTargetPresentation(out bool isVisible, out UnitBehavior pending, out UnitBehavior confirmed)
        {
            MatchPhaseManager phases = MatchPhaseManager.Instance;
            UnitManager units = UnitManager.Instance;
            isVisible = _aiDirector != null && phases != null && units != null &&
                (phases.CurrentPhase == MatchPhase.Macro || phases.CurrentPhase == MatchPhase.Micro);
            pending = isVisible && phases.CurrentPhase == MatchPhase.Macro
                ? GetVisibleTarget(_pendingTargetPlayerId, units) : null;
            confirmed = isVisible ? GetVisibleTarget(_aiDirector.OrderedTargetPlayerId, units) : null;
        }
    }
}
