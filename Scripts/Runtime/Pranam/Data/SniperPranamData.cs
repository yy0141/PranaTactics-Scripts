using UnityEngine;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 狙撃型プラーナムの攻撃範囲、弾道性能、
    /// ズーム時の視野角および使用時の時間設定を保持します。
    /// </summary>
    [CreateAssetMenu(
        fileName = "SniperPranamData",
        menuName = "Prana Tactics/Pranam/Sniper Pranam Data",
        order = 4)]
    public sealed class SniperPranamData : AttackPranamData, IHitSlowdownPranamData
    {
        /// <summary>
        /// ユニットへの命中時に適用する移動速度の減速率です。
        /// </summary>
        [Header("Hit Slowdown")]
        [Range(0.0f, 1.0f)]
        [SerializeField]
        private float _hitSlowdownRatio;

        /// <summary>
        /// 命中時の減速が持続するゲーム内秒数です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _hitSlowdownDurationSeconds = 1.0f;

        public float HitSlowdownRatio => Mathf.Clamp01(_hitSlowdownRatio);

        public float HitSlowdownDurationSeconds => Mathf.Max(0.0f, _hitSlowdownDurationSeconds);

        /// <summary>
        /// 攻撃可能範囲を表す扇形の角度です。
        /// </summary>
        [Header("Attack Range")]
        [Range(0.0f, 360.0f)]
        [SerializeField]
        private float _angle;

        /// <summary>
        /// 原点からの攻撃可能距離を表すマス数です。
        /// </summary>
        [Min(0.0f)]
        [Tooltip("射程をマス数で指定します。小数も使用できます。実距離はボードの配置間隔から計算します。")]
        [SerializeField]
        private float _diameter;

        /// <summary>
        /// 弾または攻撃オブジェクトの攻撃力です。
        /// </summary>
        [Header("Combat Performance")]
        [Min(0.0f)]
        [SerializeField]
        private float _attackPower;

        /// <summary>
        /// シールドとの接触で消費する弾の初期耐久力です。
        /// </summary>
        [Min(-1.0f)]
        [Tooltip("弾の耐久力です。-1の場合は未設定として攻撃力を初期値に使います。")]
        [SerializeField]
        private float _bulletDurability = -1.0f;

        /// <summary>
        /// 発射された弾の移動速度です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _bulletSpeed;

        /// <summary>
        /// このスナイパーで使用する
        /// 照準表示設定です。
        /// </summary>
        [Header("Scope")]
        [SerializeField]
        private SniperScopeProfile _scopeProfile;

        /// <summary>
        /// ズーム中にカメラへ設定する垂直視野角です。
        /// </summary>
        [Range(1.0f, 179.0f)]
        [SerializeField]
        private float _zoomFieldOfView = 30.0f;

        /// <summary>
        /// 攻撃可能になるまでに必要な照準時間です。
        /// </summary>
        [Header("Timing")]
        [Min(0.0f)]
        [SerializeField]
        private float _aimTime;

        /// <summary>
        /// 攻撃後に次の行動が可能になるまでの硬直時間です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _recoveryTime;

        public float Angle
        {
            get
            {
                return _angle;
            }
        }

        public float Diameter
        {
            get
            {
                return _diameter;
            }
        }

        public float AttackPower
        {
            get
            {
                return _attackPower;
            }
        }

        public float BulletDurability => _bulletDurability >= 0.0f ? _bulletDurability : Mathf.Max(0.0f, _attackPower);

        public float BulletSpeed
        {
            get
            {
                return _bulletSpeed;
            }
        }

        public SniperScopeProfile ScopeProfile
        {
            get
            {
                return _scopeProfile;
            }
        }

        public float ZoomFieldOfView
        {
            get
            {
                return _zoomFieldOfView;
            }
        }

        public float AimTime
        {
            get
            {
                return _aimTime;
            }
        }

        public float RecoveryTime
        {
            get
            {
                return _recoveryTime;
            }
        }
    }
}
