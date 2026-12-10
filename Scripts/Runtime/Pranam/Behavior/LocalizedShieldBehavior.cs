using UnityEngine;

using PranaTactics.Match.Phases;
using PranaTactics.Unit;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 所有ユニットに接近している脅威を検出し、
    /// 最も危険な方向へ局所シールドを自動展開します。
    /// </summary>
    public sealed class LocalizedShieldBehavior : ShieldBase
    {
        /// <summary>
        /// サブ側のシールド生成距離へ適用する倍率です。
        /// </summary>
        private const float k_SubShieldDistanceMultiplier = 1.5f;

        /// <summary>
        /// シールドの厚みを考慮し、ユニットの表面から空ける距離の比率です。
        /// </summary>
        private const float k_BodyGapRatio = 0.25f;

        /// <summary>
        /// 方向ベクトルを有効と判断する最小二乗距離です。
        /// </summary>
        private const float k_MinimumDirectionSqrMagnitude = 0.0001f;

        /// <summary>
        /// 所有ユニットに対する攻撃予測コンポーネントです。
        /// </summary>
        private AttackPrediction _attackPrediction;

        /// <summary>
        /// ダメージ判定用カプセルを持たないユニットの展開距離です。
        /// </summary>
        [Header("Shield Placement")]
        [Min(0.0f)]
        [SerializeField]
        private float _shieldDistance = 5.0f;

        /// <summary>
        /// 継続コストを最後に消費してからの経過時間です。
        /// </summary>
        private float _consumptionTimer;

        public override bool RequiresInput
        {
            get
            {
                return false;
            }
        }

        /// <summary>
        /// 最も危険な脅威の方向へ局所シールドを生成します。
        /// </summary>
        public override void UsePranam()
        {
            if (_attackPrediction == null || !CanDeployShield())
            {
                return;
            }

            AttackPrediction.ThreatCluster threatCluster =
                _attackPrediction.MostDangerousCluster;

            if (threatCluster == null ||
                !TryGetDeploymentPose(threatCluster.CenterPosition, Vector3.zero,
                    out Vector3 generatePosition, out Quaternion generateRotation))
            {
                return;
            }

            CreateShieldObject(
                _playerId,
                IsMain,
                isMountRoot: true,
                generatePosition,
                generateRotation);

            _pranamBehavior.ConsumeCosts(
                _playerId,
                0,
                ShieldData.PranaCost);

            _pranamBehavior.SetRecoveryTime(
                IsMain,
                Number,
                ShieldData.RecoveryTime);

            _time = 0.0f;
        }

        /// <summary>
        /// コンポーネントが有効になったとき、
        /// 継続コスト用の時間を初期化します。
        /// </summary>
        protected override void OnEnableInternal()
        {
            base.OnEnableInternal();

            _consumptionTimer = 0.0f;
            _attackPrediction = null;
        }

        /// <summary>
        /// シールドの自動展開と継続コストの消費を更新します。
        /// </summary>
        protected override void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            MatchPhaseManager phaseManager =
                MatchPhaseManager.Instance;

            if (phaseManager == null ||
                phaseManager.CurrentPhase !=
                MatchPhase.Micro)
            {
                return;
            }

            _time += Time.deltaTime;

            UnitManager unitManager = UnitManager.Instance;
            if (unitManager == null || !unitManager.CanExecuteUnitLogic(_playerId))
            {
                return;
            }

            if (!TryResolveAttackPrediction())
            {
                return;
            }

            _consumptionTimer += Time.deltaTime;

            UsePranam();
            UpdateConsumptionCost();
        }

        /// <summary>
        /// 現在の状態で局所シールドを生成できるか判定します。
        /// </summary>
        /// <returns>
        /// 必要な参照、クールダウンおよびコスト条件を
        /// 満たす場合は<c>true</c>です。
        /// </returns>
        private bool CanDeployShield()
        {
            if (!_isInitialized || ShieldData == null ||
                MicroUnitBehavior == null ||
                _pranamBehavior == null)
            {
                return false;
            }

            if (_time <
                ShieldData.RecoveryTime)
            {
                return false;
            }

            return _pranamBehavior.CanUsePranam(
                ShieldData.ActionPointCost,
                ShieldData.PranaCost);
        }

        /// <summary>
        /// 罠の効果適用前に、コストとクールダウンを満たす局所シールドを展開します。
        /// </summary>
        /// <remarks>
        /// 発動イベントは既に同期されているため、生成やコストをネットワークへ再要求しません。
        /// 攻撃予測が持たない設置罠にも反応します。
        /// </remarks>
        internal void ApplyTrapDefense(Vector3 origin)
        {
            if (!CanDeployShield() ||
                !TryGetDeploymentPose(origin, Vector3.down, out Vector3 position, out Quaternion rotation))
            {
                return;
            }

            var generation = new PranamContext
            {
                PlayerId = _playerId,
                IsMain = IsMain,
                PranamNumber = Number,
                IsMountRoot = true,
                GeneratePosition = position,
                DefinitionId = ShieldData.name
            };
            if (!_pranamBehavior.TryApplyTrapShield(ShieldData.PrefabResourcePath,
                    position, rotation, generation))
            {
                return;
            }

            _pranamBehavior.ConsumeCosts(_playerId, 0, ShieldData.PranaCost);
            _pranamBehavior.SetRecoveryTime(IsMain, Number, ShieldData.RecoveryTime);
            _time = 0.0f;
        }

        /// <summary>
        /// 脅威の方向を向き、ユニットのダメージ判定より外側になる展開位置を求めます。
        /// </summary>
        /// <param name="threatPosition">
        /// 弾や罠など、シールドを向ける先です。
        /// </param>
        /// <param name="coincidentDirection">
        /// 脅威とユニットの中心が重なる場合の方向です。ゼロなら展開しません。
        /// </param>
        private bool TryGetDeploymentPose(Vector3 threatPosition, Vector3 coincidentDirection,
            out Vector3 position, out Quaternion rotation)
        {
            bool hasBody = MicroUnitBehavior.TryGetShieldBody(
                out Vector3 center, out float radius, out Vector3 halfAxis);
            position = center;
            rotation = Quaternion.identity;

            Vector3 direction = threatPosition - center;
            if (direction.sqrMagnitude < k_MinimumDirectionSqrMagnitude)
            {
                direction = coincidentDirection;
                if (direction == Vector3.zero)
                {
                    return false;
                }
            }

            direction.Normalize();
            float distance = _shieldDistance;
            if (hasBody)
            {
                float bodySurface = radius + Mathf.Abs(Vector3.Dot(halfAxis, direction));
                float gap = (radius + halfAxis.magnitude) * k_BodyGapRatio;
                distance = bodySurface + gap;
            }

            if (!IsMain)
            {
                distance *= k_SubShieldDistanceMultiplier;
            }

            position += direction * distance;
            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.99f
                ? Vector3.forward : Vector3.up;
            rotation = Quaternion.LookRotation(direction, up);
            return true;
        }

        /// <summary>
        /// 所有ユニットから攻撃予測コンポーネントを取得します。
        /// </summary>
        /// <returns>
        /// 有効な攻撃予測コンポーネントを取得できた場合は
        /// <c>true</c>です。
        /// </returns>
        private bool TryResolveAttackPrediction()
        {
            if (_attackPrediction != null)
            {
                return true;
            }

            if (MicroUnitBehavior == null)
            {
                return false;
            }

            _attackPrediction =
                MicroUnitBehavior.GetAttackPrediction();

            if (_attackPrediction != null)
            {
                return true;
            }

            Debug.LogWarning(
                $"{nameof(LocalizedShieldBehavior)}: " +
                $"{nameof(AttackPrediction)}を取得できません。",
                this);

            return false;
        }

        /// <summary>
        /// 設定された時間間隔ごとに行動力コストを消費します。
        /// </summary>
        private void UpdateConsumptionCost()
        {
            if (ShieldData == null ||
                _pranamBehavior == null)
            {
                return;
            }

            float consumptionInterval =
                ShieldData.ConsumptionInterval;

            if (consumptionInterval <= 0.0f ||
                _consumptionTimer <
                consumptionInterval)
            {
                return;
            }

            _consumptionTimer = 0.0f;

            int actionPointCost =
                ShieldData.ActionPointCost;

            if (actionPointCost <= 0)
            {
                return;
            }

            if (!_pranamBehavior.CanUsePranam(
                    actionPointCost,
                    0.0f))
            {
                return;
            }

            _pranamBehavior.ConsumeCosts(
                _playerId,
                actionPointCost,
                0.0f);
        }
    }
}
