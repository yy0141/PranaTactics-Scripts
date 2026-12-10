using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 同じ一斉射の弾で射線の先読みと、発射までの停止を共有します。
    /// </summary>
    internal sealed class AiDelayedLaunchGuard
    {
        /// <summary>
        /// 一斉射につき射線を再確認する最短間隔です。
        /// </summary>
        private const float k_ProbeInterval = 0.06f;

        /// <summary>
        /// 同じ歩行区間に収まるときだけ、発射位置まで確認する時間の上限です。
        /// </summary>
        private const float k_LaunchPredictionLimit = 0.25f;

        /// <summary>
        /// 移動の先読みと停止を適用する所有Unitです。
        /// </summary>
        private readonly MicroUnitBehavior _owner;

        /// <summary>
        /// まだ発射または破棄されていない弾の数です。
        /// </summary>
        private int _pendingProjectiles;

        /// <summary>
        /// 次に射線を確認できる時刻です。
        /// </summary>
        private float _nextProbeAt;
        private float _probeHorizon;

        /// <summary>
        /// 現在の射線を確保するために停止中かどうかです。
        /// </summary>
        private bool _isHolding;

        internal (string Volley, bool IsMain) Key { get; }
        internal bool CanProbe => !_isHolding && Time.time >= _nextProbeAt && _owner != null;

        internal AiDelayedLaunchGuard(MicroUnitBehavior owner, (string Volley, bool IsMain) key)
        {
            _owner = owner;
            Key = key;
        }

        /// <summary>
        /// 発射待ちの弾を一斉射に追加します。
        /// </summary>
        internal void AddProjectile()
        {
            _pendingProjectiles++;
        }

        /// <summary>
        /// 最後の弾が発射または破棄された時点で移動を再開します。
        /// </summary>
        internal void ReleaseProjectile()
        {
            if (--_pendingProjectiles == 0 && _owner != null)
            {
                _owner.ReleaseAiDelayedLaunch(this);
            }
        }

        /// <summary>
        /// 発射前の短い区間だけを先読みし、一斉射につき一定間隔で予測を共有します。
        /// </summary>
        internal bool TryPredictDisplacement(float remaining, out Vector3 displacement)
        {
            displacement = Vector3.zero;
            if (!CanProbe || remaining <= 0.0f)
            {
                return false;
            }

            _probeHorizon = Mathf.Min(remaining, k_ProbeInterval + 2.0f * Time.deltaTime);
            bool canPredict = _owner.TryPredictAiLaunchDisplacement(_probeHorizon, out displacement);
            _nextProbeAt = Time.time + (canPredict ? k_ProbeInterval : Mathf.Max(0.001f, Time.deltaTime * 0.5f));
            return canPredict;
        }

        /// <summary>
        /// 移動を続けると現在の射線を失う場合に、その場で発射を待ちます。
        /// </summary>
        internal void PreserveLane(Vector3 origin, Vector3 displacement, Vector3 target, float radius,
            float remaining, float riseClearance = 0.0f)
        {
            if (IsClear(origin + displacement))
            {
                return;
            }

            float nextFrame = 2.0f * Time.deltaTime;
            if (_probeHorizon > nextFrame &&
                _owner.TryPredictAiLaunchDisplacement(nextFrame, out Vector3 nextDisplacement) &&
                IsClear(origin + nextDisplacement))
            {
                _nextProbeAt = Time.time + Mathf.Max(0.001f, Time.deltaTime * 0.5f);
                return;
            }

            if ((remaining > _probeHorizon && remaining <= k_LaunchPredictionLimit &&
                    _owner.TryPredictAiLaunchDisplacement(remaining, out Vector3 launchDisplacement,
                        requireCompletePrediction: true) && IsClear(origin + launchDisplacement)) ||
                !IsClear(origin))
            {
                return;
            }

            _isHolding = true;
            _owner.HoldAiDelayedLaunch(this);

            bool IsClear(Vector3 position) =>
                AiProjectileClearance.HasClearPreparationLane(position, target, radius, riseClearance);
        }
    }
}
