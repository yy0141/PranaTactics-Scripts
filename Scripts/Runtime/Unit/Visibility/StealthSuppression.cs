using UnityEngine;

namespace PranaTactics.Unit
{
    /// <summary>
    /// ステルスの発動要求を維持したまま、一時的にその効果を無効化します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitBehavior))]
    public sealed class StealthSuppression : MonoBehaviour
    {
        private UnitBehavior _unit;
        private float _expiresAt;
        private bool _wasActive;

        public bool IsActive => enabled && gameObject.activeInHierarchy && Time.time < _expiresAt;

        /// <summary>
        /// 所有ユニットを取得します。
        /// </summary>
        private void Awake()
        {
            _unit = GetComponent<UnitBehavior>();
        }

        /// <summary>
        /// 同時に受けた干渉のうち、最も遅い終了時刻まで無効化します。
        /// </summary>
        public void Apply(float duration)
        {
            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0.0f)
            {
                return;
            }
            if (_unit == null)
            {
                _unit = GetComponent<UnitBehavior>();
            }
            enabled = true;
            _expiresAt = Mathf.Max(_expiresAt, Time.time + duration);
            _wasActive = true;
            _unit.RefreshStealthPresentation();
        }

        /// <summary>
        /// 終了時に現在の兵装状態を表示へ反映し、撃破時は干渉を解除します。
        /// </summary>
        private void Update()
        {
            if (_unit.GetUnitStatus() == null || !_unit.GetUnitStatus().IsAlive)
            {
                _expiresAt = 0.0f;
            }
            if (_wasActive && !IsActive)
            {
                _wasActive = false;
                _unit.RefreshStealthPresentation();
            }
        }

        /// <summary>
        /// プールへの返却や非表示化で無効化期限をリセットします。
        /// </summary>
        private void OnDisable()
        {
            _expiresAt = 0.0f;
            _wasActive = false;
            if (_unit != null)
            {
                _unit.RefreshStealthPresentation();
            }
        }
    }
}
