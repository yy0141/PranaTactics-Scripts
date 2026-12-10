#if UNITY_EDITOR || PRANAM_CAPTURE
using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 追尾弾の撮影用に、攻撃者から見て横に長い楕円上へ敵を移動させます。
    /// </summary>
    internal sealed class PranamCaptureOrbit
    {
        /// <summary>
        /// 楕円運動する敵と、開始時の攻撃者を基準にした軌道・速度です。
        /// </summary>
        private readonly UnitBehavior _enemy;
        private readonly Vector3 _center;
        private readonly Vector3 _forward;
        private readonly Vector3 _right;
        private readonly float _lateralRadius;
        private readonly float _depthRadius;
        private readonly float _speed;

        /// <summary>
        /// ミクロ座標を通常のマップ座標へ移す差分です。
        /// </summary>
        private readonly Vector3 _mapOffset;
        private float _angle;

        /// <summary>
        /// 初期位置を楕円の奥側とし、射程の余裕に収まる横幅を設定します。
        /// </summary>
        public PranamCaptureOrbit(UnitBehavior enemy, Vector3 attackerPosition, float range, float speed)
        {
            _enemy = enemy;
            Vector3 offset = enemy.MicroUnitBehavior.transform.position - attackerPosition;
            offset.y = 0.0f;
            _forward = offset.sqrMagnitude > Mathf.Epsilon ? offset.normalized : Vector3.forward;
            _right = Vector3.Cross(Vector3.up, _forward);
            float margin = Mathf.Max(0.0f, range - offset.magnitude);
            _lateralRadius = Mathf.Min(margin * 0.6f, 40.0f);
            _depthRadius = _lateralRadius / 3.0f;
            _center = enemy.MicroUnitBehavior.transform.position - _forward * _depthRadius;
            _mapOffset = enemy.TacticalMapUnitBehavior.transform.position - enemy.MicroUnitBehavior.transform.position;
            _speed = Mathf.Max(1.0f, speed);
        }

        /// <summary>
        /// 移動ロックを守り、接線の長さで速度を補正して楕円上へ移動します。
        /// </summary>
        public void Tick()
        {
            if (_enemy == null || !_enemy.Status.IsAlive || _enemy.MicroUnitBehavior.IsMovementLocked ||
                Time.deltaTime <= 0.0f || _lateralRadius <= Mathf.Epsilon)
            {
                return;
            }
            Vector3 tangent = _right * (_lateralRadius * Mathf.Cos(_angle)) -
                _forward * (_depthRadius * Mathf.Sin(_angle));
            _angle += _speed / tangent.magnitude * Time.deltaTime;
            Vector3 position = _center + _right * (_lateralRadius * Mathf.Sin(_angle)) +
                _forward * (_depthRadius * Mathf.Cos(_angle));
            _enemy.MicroUnitBehavior.LerpMoveToPosition(position);
        }

        /// <summary>
        /// 通常のマップ上の敵アイコンも実際の移動へ追従させます。
        /// </summary>
        public void SyncMap()
        {
            if (_enemy != null)
            {
                _enemy.TacticalMapUnitBehavior.transform.position = _enemy.MicroUnitBehavior.transform.position + _mapOffset;
            }
        }

        /// <summary>
        /// 手動操作へ移るときに現在位置で直接移動を終えます。
        /// </summary>
        public void Stop()
        {
            if (_enemy != null)
            {
                _enemy.MicroUnitBehavior.LerpMoveToPosition(_enemy.MicroUnitBehavior.transform.position);
            }
        }
    }
}
#endif
