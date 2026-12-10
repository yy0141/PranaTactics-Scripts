using System;
using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// 被弾表示の対象判定、購読とフェード状態を管理します。
    /// </summary>
    public sealed class DamageVignettePresenter : IDisposable
    {
        private readonly Func<DamageVignetteProfile> _readProfile;
        private readonly Func<float> _time;
        private readonly Action _invalidate;
        private float _hitTime;
        private float _intensity;
        private UnitBehavior _damagedUnit;
        private bool _isConnected;

        public float Intensity => _intensity;

        /// <summary>
        /// 表示設定、時計と描画更新の接続先を受け取ります。
        /// </summary>
        public DamageVignettePresenter(Func<DamageVignetteProfile> readProfile, Func<float> time, Action invalidate)
        {
            _readProfile = readProfile ?? throw new ArgumentNullException(nameof(readProfile));
            _time = time ?? throw new ArgumentNullException(nameof(time));
            _invalidate = invalidate ?? throw new ArgumentNullException(nameof(invalidate));
        }

        /// <summary>
        /// 有効な画面だけが被弾通知を受け取るようにします。
        /// </summary>
        public void Connect()
        {
            if (!_isConnected)
            {
                UnitBehavior.DamageApplied += OnDamageApplied;
                _isConnected = true;
                _intensity = 0.0f;
                _invalidate();
            }
        }

        /// <summary>
        /// 被弾通知と表示対象の参照を解除します。
        /// </summary>
        public void Dispose()
        {
            if (_isConnected)
            {
                UnitBehavior.DamageApplied -= OnDamageApplied;
                _isConnected = false;
            }

            _damagedUnit = null;
            _intensity = 0.0f;
        }

        /// <summary>
        /// ローカルプレイヤーへの敵の攻撃だけを表示し、連続被弾では表示時間を更新します。
        /// </summary>
        private void OnDamageApplied(UnitBehavior target, int attackerId)
        {
            UnitManager manager = UnitManager.Instance;

            if (_readProfile() == null || manager == null || attackerId < 0 || manager.ControlledUnitId < 0 ||
                !manager.TryGetUnit(manager.ControlledUnitId, out UnitBehavior localUnit) || target != localUnit ||
                !manager.TryGetUnit(attackerId, out UnitBehavior attacker) || attacker == target ||
                attacker.GetTeamId() < 0 || target.GetTeamId() < 0 || attacker.GetTeamId() == target.GetTeamId())
            {
                return;
            }

            _damagedUnit = target;
            _hitTime = _time();
            _intensity = 1f;
            _invalidate();
        }

        /// <summary>
        /// ポーズ中でも時間経過に応じて縁の赤色を滑らかに消します。
        /// </summary>
        public void Refresh(float time)
        {
            if (_intensity <= 0f)
            {
                return;
            }

            UnitManager manager = UnitManager.Instance;

            if (_readProfile() == null)
            {
                _intensity = 0f;
                _invalidate();

                return;
            }

            bool isStillLocalUnit = manager != null && _damagedUnit != null &&
                manager.TryGetUnit(manager.ControlledUnitId, out UnitBehavior localUnit) && localUnit == _damagedUnit;
            float elapsed = time - _hitTime - _readProfile().HoldDuration;

            _intensity = isStillLocalUnit ? 1f - Mathf.SmoothStep(
                0f,
                1f,
                Mathf.Clamp01(
                elapsed / _readProfile().FadeDuration)) : 0f;
            _invalidate();
        }

    }
}
