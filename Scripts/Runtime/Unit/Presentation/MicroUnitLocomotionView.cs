using UnityEngine;

namespace PranaTactics.Unit.Presentation
{
    /// <summary>
    /// ミクロユニットの移動量と空中状態を、表示モデルのAnimatorへ反映します。
    /// </summary>
    /// <remarks>
    /// Root Motionは使用せず、遠隔ユニットも補間後の位置から表示を更新します。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class MicroUnitLocomotionView : MonoBehaviour
    {
        /// <summary>
        /// 移動速度パラメーターの識別子です。
        /// </summary>
        private static readonly int s_speedParameter = Animator.StringToHash("Speed");

        /// <summary>
        /// 空中状態パラメーターの識別子です。
        /// </summary>
        private static readonly int s_airborneParameter = Animator.StringToHash("Airborne");

        /// <summary>
        /// 移動状態を取得するミクロユニットです。
        /// </summary>
        [SerializeField]
        private MicroUnitBehavior _microUnit;

        /// <summary>
        /// 表示専用のAnimatorです。
        /// </summary>
        [SerializeField]
        private Animator _animator;

        /// <summary>
        /// 前回更新時のユニット位置です。
        /// </summary>
        private Vector3 _previousPosition;

        /// <summary>
        /// 必須参照を取得し、アニメーションによる移動を無効にします。
        /// </summary>
        private void Awake()
        {
            if (_microUnit == null)
            {
                _microUnit = GetComponentInParent<MicroUnitBehavior>();
            }

            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>(true);
            }

            if (_microUnit == null || _animator == null)
            {
                Debug.LogError("ミクロモデルのアニメーション参照が不足しています。", this);
                enabled = false;
                return;
            }

            _animator.applyRootMotion = false;
        }

        /// <summary>
        /// フェイズ切り替え前の移動量を持ち越さないよう初期化します。
        /// </summary>
        private void OnEnable()
        {
            if (_microUnit != null)
            {
                _previousPosition = _microUnit.transform.position;
            }

            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.SetFloat(s_speedParameter, 0.0f);
                _animator.SetBool(s_airborneParameter, false);
            }
        }

        /// <summary>
        /// ゲーム側の移動と補間が完了した位置から表示パラメーターを設定します。
        /// </summary>
        /// <remarks>
        /// 歩行と走行を区別するため、実移動速度をキャラクターの基本速度で正規化します。
        /// </remarks>
        private void LateUpdate()
        {
            Vector3 position = _microUnit.transform.position;
            Vector3 difference = position - _previousPosition;
            _previousPosition = position;
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0.0f || _animator.runtimeAnimatorController == null)
            {
                return;
            }

            float referenceSpeed = _microUnit.UnitStatus != null
                ? Mathf.Max(0.1f, _microUnit.UnitStatus.MoveSpeed)
                : 26.0f;
            float speed = new Vector2(difference.x, difference.z).magnitude / deltaTime;
            float normalizedSpeed = speed > referenceSpeed * 4.0f
                ? 0.0f
                : Mathf.Clamp01(speed / referenceSpeed);
            _animator.SetFloat(s_speedParameter, normalizedSpeed, 0.1f, deltaTime);
            _animator.SetBool(s_airborneParameter, _microUnit.IsAirborne);
        }
    }
}
