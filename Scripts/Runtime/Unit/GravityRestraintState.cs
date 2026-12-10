using UnityEngine;

namespace PranaTactics.Unit
{
    /// <summary>
    /// 重力罠による移動停止の期限を管理します。旋回、照準、攻撃には干渉しません。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityRestraintState : MonoBehaviour
    {
        private float _expiresAt;
        private UnitBehavior _unit;

        public bool IsActive => isActiveAndEnabled && Time.time < _expiresAt;
        public float RemainingDuration => IsActive ? _expiresAt - Time.time : 0.0f;

        /// <summary>
        /// 所有するユニットを取得します。
        /// </summary>
        private void Awake()
        {
            _unit = GetComponent<UnitBehavior>();
        }

        /// <summary>
        /// 死亡、Micro離脱、対象の再生成で古い拘束を終了します。
        /// </summary>
        private void Update()
        {
            if (_unit != null && (_unit.GetUnitStatus() == null || !_unit.GetUnitStatus().IsAlive ||
                _unit.GetMicroUnitBehavior() == null || !_unit.GetMicroUnitBehavior().gameObject.activeInHierarchy))
            {
                Remove();
            }
        }

        /// <summary>
        /// 有効な拘束のうち最も遅い期限まで移動停止を延長します。
        /// </summary>
        public void Apply(float duration)
        {
            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0.0f)
            {
                return;
            }
            enabled = true;
            _expiresAt = Mathf.Max(_expiresAt, Time.time + duration);
        }

        /// <summary>
        /// 他の移動ロックを解除せず、この拘束のみ終了します。
        /// </summary>
        public void Remove()
        {
            _expiresAt = 0.0f;
        }

        /// <summary>
        /// 再生成または無効化したユニットに古い拘束を持ち越しません。
        /// </summary>
        private void OnDisable()
        {
            Remove();
        }
    }
}
