using System;
using UnityEngine;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 地形の形状によらず共有する身体寸法と移動能力を設定します。
    /// </summary>
    [Serializable]
    public sealed class MicroTraversalSettings
    {
        /// <summary>
        /// 受理された登坂移動にだけ適用する、装備による最大跳躍高度の倍率です。
        /// </summary>
        private float _climbMultiplier = 1.0f;
        /// <summary>
        /// 身体のカプセル半径です。
        /// </summary>
        [Min(0.05f)]
        [SerializeField]
        private float _radius = 0.45f;
        /// <summary>
        /// 身体の最低高さです。モデルの足元オフセットの2倍も考慮します。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _bodyHeight = 2.0f;
        /// <summary>
        /// 身体カプセルの高さに対して、歩行で越えられる段差の割合です。
        /// </summary>
        [Range(0.0f, 0.5f)]
        [Tooltip("身体カプセルの高さに対する割合です。0.2なら身体の高さの20%まで、ジャンプせず歩行します。")]
        [SerializeField]
        private float _stepHeightRatio = 0.25f;
        /// <summary>
        /// 接地できる最大傾斜です。
        /// </summary>
        [Range(1.0f, 80.0f)]
        [SerializeField]
        private float _maximumSlope = 50.0f;
        /// <summary>
        /// 一回のジャンプで上昇できる最大高度です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _maximumJumpHeight = 150.0f;
        /// <summary>
        /// 一回のジャンプで越えられる最大水平距離です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _maximumJumpDistance = 12.0f;
        /// <summary>
        /// 下降先の足場を探す最大距離です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _maximumDrop = 150.0f;
        /// <summary>
        /// 上昇と落下に共通の重力加速度です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _gravity = 75.0f;
        /// <summary>
        /// 段差の高さに応じた滞空時間の短縮を有効にします。
        /// </summary>
        [SerializeField]
        private bool _useHeightBasedJumpTiming = true;
        /// <summary>
        /// 横軸が段差の実高、縦軸が目標滞空秒数です。必要な水平移動時間は下限として確保します。
        /// </summary>
        [Tooltip("横軸: 建物表面の実際の高低差（ワールド単位） / 縦軸: 目標滞空時間（秒）。マスの段数は使用しません。")]
        [SerializeField]
        private AnimationCurve _jumpDurationByHeight = AnimationCurve.Linear(0.0f, 0.8f, 130.0f, 1.5f);
        /// <summary>
        /// 水平速度が目標速度へ近づく加速度です。
        /// </summary>
        [Min(0.1f)]
        [SerializeField]
        private float _acceleration = 100.0f;
        /// <summary>
        /// マス中心の手前で丸める曲がり角の最大距離です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _cornerRadius = 1.5f;
        /// <summary>
        /// 指定経路から左右へ迂回できる最大距離です。0で迂回を無効にします。
        /// </summary>
        [Range(0.0f, 8.0f)]
        [SerializeField]
        private float _maximumRouteDeviation = 3.0f;
        /// <summary>
        /// 事前に足場を調べる間隔です。
        /// </summary>
        [Range(0.1f, 1.0f)]
        [SerializeField]
        private float _sampleSpacing = 0.35f;
        /// <summary>
        /// 接地面と身体の間に設ける余白です。
        /// </summary>
        [Range(0.005f, 0.1f)]
        [SerializeField]
        private float _skin = 0.03f;
        /// <summary>
        /// 実地形のレイヤーです。0の場合はBuildingsが使用するWallを使用します。
        /// </summary>
        [SerializeField]
        private LayerMask _terrainLayers;
        /// <summary>
        /// マスの段数を使わず実地形を探す上下のワールド座標範囲です。
        /// </summary>
        [Min(1.0f)]
        [SerializeField]
        private float _surfaceProbeRange = 10000.0f;

        /// <summary>
        /// マス中心に身体が収まらない場合、同じ支持面上で立ち位置を探す最大距離です。
        /// </summary>
        [Min(0.0f)]
        [SerializeField]
        private float _standingSearchRadius = 0.9f;

        public float StandingSearchRadius => Mathf.Max(0.0f, _standingSearchRadius);

        public float Radius => Mathf.Max(0.05f, _radius);
        public float BodyHeight => Mathf.Max(Radius * 2.0f, _bodyHeight);
        public float MinimumGroundNormal => Mathf.Cos(Mathf.Clamp(_maximumSlope, 1.0f, 80.0f) * Mathf.Deg2Rad);
        public float MaximumJumpHeight => Mathf.Max(0.1f, _maximumJumpHeight) * _climbMultiplier;
        public float MaximumJumpDistance => Mathf.Max(0.1f, _maximumJumpDistance);
        public float MaximumDrop => Mathf.Max(0.1f, _maximumDrop);
        public float Gravity => Mathf.Max(0.1f, _gravity);
        public float Acceleration => Mathf.Max(0.1f, _acceleration);
        public float CornerRadius => Mathf.Max(0.0f, _cornerRadius);
        public float MaximumRouteDeviation => Mathf.Clamp(_maximumRouteDeviation, 0.0f, 8.0f);
        public float SampleSpacing => Mathf.Clamp(_sampleSpacing, 0.1f, 1.0f);
        public float Skin => Mathf.Clamp(_skin, 0.005f, 0.1f);
        public int TerrainLayers => _terrainLayers.value != 0 ? _terrainLayers.value : LayerMask.GetMask("Wall");
        public float SurfaceProbeRange => Mathf.Max(1.0f, _surfaceProbeRange);

        /// <summary>
        /// 共通アセットを変更せず、このUnitの登坂移動に必要な跳躍高度を設定します。
        /// </summary>
        public void SetClimbMultiplier(float multiplier)
        {
            _climbMultiplier = !float.IsNaN(multiplier) && !float.IsInfinity(multiplier)
                ? Mathf.Max(1.0f, multiplier) : 1.0f;
        }

        /// <summary>
        /// 地形判定に使用する身体カプセルの高さから、小段差を歩行できる高さを計算します。
        /// </summary>
        public float GetStepHeight(float bodyHeight)
        {
            return Mathf.Max(BodyHeight, bodyHeight) * Mathf.Clamp(_stepHeightRatio, 0.0f, 0.5f);
        }

        /// <summary>
        /// 段差が低いほど短い目標滞空時間を返します。重力だけの場合より長くはしません。
        /// </summary>
        public float GetJumpDuration(float height, float naturalDuration, float horizontalDuration)
        {
            if (!_useHeightBasedJumpTiming || _jumpDurationByHeight == null || _jumpDurationByHeight.length == 0)
            {
                return naturalDuration;
            }

            float desired = _jumpDurationByHeight.Evaluate(Mathf.Abs(height));
            if (float.IsNaN(desired) || float.IsInfinity(desired))
            {
                return naturalDuration;
            }

            return Mathf.Min(naturalDuration, Mathf.Max(0.1f, desired, horizontalDuration));
        }
    }
}
