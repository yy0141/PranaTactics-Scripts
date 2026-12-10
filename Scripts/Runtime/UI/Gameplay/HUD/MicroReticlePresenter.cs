using System;
using UnityEngine;

using PranaTactics.Combat;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    public readonly struct MicroReticlePresentation
    {
        public bool IsVisible { get; }
        public bool IsAiming { get; }
        public bool IsHit { get; }

        public MicroReticlePresentation(bool isVisible, bool isAiming, bool isHit)
        {
            IsVisible = isVisible;
            IsAiming = isAiming;
            IsHit = isHit;
        }
    }

    /// <summary>
    /// 照準の表示可否、操作引き継ぎと公開可能な攻撃結果を管理します。
    /// </summary>
    public sealed class MicroReticlePresenter : IDisposable
    {
        private readonly Func<MicroReticleProfile> _readProfile;
        private readonly Func<float> _time;
        private readonly Action<CombatFeedbackResult> _showResult;
        private readonly Action _resetMarkers;
        private UnitBehavior _unit;
        private SniperScopeController _scope;
        private float _hitUntil;
        private bool _isConnected;

        /// <summary>
        /// 表示設定、時計と描画先を受け取ります。
        /// </summary>
        public MicroReticlePresenter(Func<MicroReticleProfile> readProfile, Func<float> time,
            Action<CombatFeedbackResult> showResult, Action resetMarkers)
        {
            _readProfile = readProfile ?? throw new ArgumentNullException(nameof(readProfile));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _showResult = showResult ?? throw new ArgumentNullException(nameof(showResult));
            _resetMarkers = resetMarkers ?? throw new ArgumentNullException(nameof(resetMarkers));
        }

        /// <summary>
        /// 表示中の照準だけが確定結果を受け取ります。
        /// </summary>
        public void Connect()
        {
            if (!_isConnected)
            {
                CombatFeedbackEvents.ResultConfirmed += OnCombatResultConfirmed;
                _isConnected = true;
                _hitUntil = 0.0f;
            }
        }

        /// <summary>
        /// 確定結果の購読と古い操作対象を解除します。
        /// </summary>
        public void Dispose()
        {
            if (_isConnected)
            {
                CombatFeedbackEvents.ResultConfirmed -= OnCombatResultConfirmed;
                _isConnected = false;
            }

            _resetMarkers();
            _unit = null;
            _scope = null;
        }

        /// <summary>
        /// 実際のカメラ、フェイズと操作対象から描画状態を返します。
        /// </summary>
        public MicroReticlePresentation Present()
        {
            UnitManager manager = UnitManager.Instance;
            UnitBehavior localUnit = null;
            if (manager != null)
            {
                manager.TryGetUnit(manager.ControlledUnitId, out localUnit);
            }

            if (_unit != localUnit)
            {
                RefreshControlledUnit(localUnit);
            }

            MicroUnitBehavior micro = _unit != null ? _unit.GetMicroUnitBehavior() : null;
            Camera camera = micro != null ? micro.UnitCamera : null;
            bool isAiming = _scope != null && _scope.IsAiming;
            bool isVisible = camera != null && (camera.isActiveAndEnabled || isAiming) &&
                MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro &&
                _unit.GetTacticalMapUnitBehavior() != null && !_unit.GetTacticalMapUnitBehavior().IsMapMode &&
                _unit.GetUnitStatus() != null && _unit.GetUnitStatus().CurrentHealth > 0.0f;
            if (!isVisible)
            {
                _resetMarkers();
                _hitUntil = 0.0f;
            }

            return new MicroReticlePresentation(isVisible, isAiming, _time() < _hitUntil);
        }

        /// <summary>
        /// 公開可能な確定結果を、対応する発動元の照準へ表示します。
        /// </summary>
        private void OnCombatResultConfirmed(CombatFeedbackResult result)
        {
            if (_readProfile() == null || !CombatFeedbackVisibility.CanPresent(result))
            {
                return;
            }

            UnitManager.Instance.TryGetUnit(result.AttackerId, out UnitBehavior attacker);
            if (_unit != attacker)
            {
                RefreshControlledUnit(attacker);
            }

            if (result.Kind == CombatFeedbackKind.UnitHit || result.Kind == CombatFeedbackKind.Elimination)
            {
                _hitUntil = _time() + _readProfile().HitDuration;
            }

            _showResult(result);
        }

        /// <summary>
        /// 操作対象とスコープ参照を更新して古い結果を消去します。
        /// </summary>
        private void RefreshControlledUnit(UnitBehavior unit)
        {
            _unit = unit;
            MicroUnitBehavior micro = unit != null ? unit.GetMicroUnitBehavior() : null;
            _scope = micro != null ? micro.GetComponentInChildren<SniperScopeController>(true) : null;
            _hitUntil = 0.0f;
            _resetMarkers();
        }

    }
}
