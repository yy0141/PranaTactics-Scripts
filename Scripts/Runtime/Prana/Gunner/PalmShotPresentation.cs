using System.Collections;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// GunnerとSniperの構えを左右別に管理し、発射後に元の姿勢へ戻します。
    /// </summary>
    [DefaultExecutionOrder(32060)]
    [DisallowMultipleComponent]
    internal sealed class PalmShotPresentation : MonoBehaviour
    {
        private const float k_IntervalTolerance = 0.08f;
        private readonly Hand[] _hands = new Hand[2];

        /// <summary>
        /// 対応する骨格の場合に、対象を向く手のひらの位置を取得します。
        /// </summary>
        internal static bool TryGetOrigin(UnitBehavior owner, bool isMain, Vector3 target, out Vector3 origin)
        {
            origin = default;
            MicroUnitBehavior micro = owner?.MicroUnitBehavior;
            if (micro == null || owner.Status?.UnitName == "Bot")
            {
                return false;
            }
            UnbraArmPose pose = UnbraArmPose.Create(micro.Model?.transform, isMain, false);
            if (pose == null)
            {
                return false;
            }
            origin = pose.GetPalmShotOrigin(micro.transform, target);
            return true;
        }

        /// <summary>
        /// 発射対象の現在位置を取得します。対象を失った場合はユニットの前方を使用します。
        /// </summary>
        internal static Vector3 ResolveTarget(Transform facing, int playerId)
        {
            if (UnitManager.Instance != null && UnitManager.Instance.TryGetUnit(playerId, out UnitBehavior target) &&
                target.MicroUnitBehavior != null)
            {
                return target.MicroUnitBehavior.transform.position;
            }
            return facing.position + facing.forward * 20.0f;
        }

        /// <summary>
        /// 構えを開始または継続し、この弾を発射するまでの待ち時間を返します。
        /// </summary>
        internal float Register(UnitBehavior owner, PranamContext context)
        {
            int slot = context.IsMain ? 0 : 1;
            Hand hand = _hands[slot];
            if (hand == null)
            {
                UnbraArmPose pose = UnbraArmPose.Create(owner.MicroUnitBehavior.Model?.transform, context.IsMain, false);
                if (pose == null)
                {
                    return 0.0f;
                }
                hand = new Hand(owner, context.IsMain, pose);
                _hands[slot] = hand;
            }
            return hand.Register(context);
        }

        /// <summary>
        /// 入力が終わった側の連射維持を解除します。準備済みの弾は発射まで構えを保持します。
        /// </summary>
        internal void StopContinuous(bool isMain)
        {
            _hands[isMain ? 0 : 1]?.StopContinuous();
        }

        /// <summary>
        /// 最初の発射音を弾の飛行開始に合わせます。
        /// </summary>
        internal static void RequestFireSound(PranamBehavior behavior, MicroUnitBehavior micro, bool isMain,
            PranamData data, PranamSoundEvent sound, Vector3 position, Vector3 forward)
        {
            if (micro != null && micro.TryGetComponent(out PalmShotPresentation presentation))
            {
                Hand hand = presentation._hands[isMain ? 0 : 1];
                float delay = hand?.LaunchDelay ?? 0.0f;
                if (delay > 0.0f)
                {
                    behavior.StartCoroutine(PlayFireSoundAfterDelay(behavior, micro.transform, data, sound, position, forward, delay));
                    return;
                }
            }
            behavior.RequestPranamSound(data, sound, position, forward);
        }

        private static IEnumerator PlayFireSoundAfterDelay(PranamBehavior behavior, Transform owner, PranamData data,
            PranamSoundEvent sound, Vector3 position, Vector3 forward, float delay)
        {
            Vector3 start = owner.position;
            yield return new WaitForSeconds(delay);
            if (owner != null && (MatchPhaseManager.Instance == null || MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro))
            {
                behavior.RequestPranamSound(data, sound, position + owner.position - start, forward);
            }
        }

        private void Update()
        {
            foreach (Hand hand in _hands)
            {
                hand?.Restore();
            }
        }

        private void LateUpdate()
        {
            if (MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Micro)
            {
                ClearHands();
                return;
            }
            for (int i = 0; i < _hands.Length; i++)
            {
                Hand hand = _hands[i];
                if (hand == null)
                {
                    continue;
                }
                if (hand.IsComplete)
                {
                    hand.Dispose();
                    _hands[i] = null;
                }
                else
                {
                    hand.Render(null);
                }
            }
        }

        private void OnDisable()
        {
            ClearHands();
        }

        private void ClearHands()
        {
            for (int i = 0; i < _hands.Length; i++)
            {
                _hands[i]?.Dispose();
                _hands[i] = null;
            }
        }

        /// <summary>
        /// 一方の腕の発射待ち、連射の保持、復帰を管理します。
        /// </summary>
        private sealed class Hand
        {
            private readonly Transform _facing;
            private readonly UnbraArmPose _pose;
            private readonly UnbraFirstPersonArm _firstPerson;
            private float _started = Time.time;
            private float _lastLaunch;
            private float _holdUntil;
            private int _targetId;

            internal bool IsComplete => Time.time >= _holdUntil + ShooterAttackTiming.k_ReturnSeconds;
            internal float LaunchDelay => Mathf.Max(0.0f, _lastLaunch - Time.time);

            internal Hand(UnitBehavior owner, bool isMain, UnbraArmPose pose)
            {
                _facing = owner.MicroUnitBehavior.transform;
                _pose = pose;
                _firstPerson = UnbraFirstPersonArm.Create(owner, isMain, () => !IsComplete, Render);
            }

            internal float Register(PranamContext context)
            {
                float now = Time.time;
                if (_lastLaunch > 0.0f && now > _holdUntil)
                {
                    _started = now;
                }
                _targetId = context.TargetPlayerId;
                _lastLaunch = Mathf.Max(now, _started + ShooterAttackTiming.k_ReachSeconds + ShooterAttackTiming.k_PalmGenerationSeconds);
                _holdUntil = Mathf.Max(_lastLaunch, context.PalmShotInterval > 0.0f
                    ? now + context.PalmShotInterval + k_IntervalTolerance : _lastLaunch);
                return _lastLaunch - now;
            }

            internal void StopContinuous()
            {
                _holdUntil = Mathf.Max(Time.time, _lastLaunch);
            }

            internal void Render(Camera camera)
            {
                float weight = ShooterAttackTiming.ReachWeight(Time.time - _started) *
                    ShooterAttackTiming.ReturnWeight(Time.time - _holdUntil);
                _pose.ApplyPalmShot(_facing, ResolveTarget(_facing, _targetId), weight, camera);
            }

            internal void Restore()
            {
                _pose.Restore();
            }

            internal void Dispose()
            {
                Restore();
                _firstPerson?.Dispose();
            }
        }
    }
}
