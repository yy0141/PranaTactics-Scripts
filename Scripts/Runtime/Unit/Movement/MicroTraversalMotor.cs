using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 接地・カプセル衝突・加速・重力を使い、プレイヤーとAIの経路を連続して実行します。
    /// </summary>
    public sealed class MicroTraversalMotor
    {
        private readonly MicroTraversalSettings _settings;
        private readonly MicroTerrainQuery _terrain;
        private readonly MicroTraversalPlanner _planner;
        private readonly List<MicroTraversalLeg> _legs = new();
        private readonly List<MicroTraversalLeg> _replacementLegs = new();
        private readonly float _footOffset;
        private Vector3 _feet;
        private Vector3 _velocity;
        private Vector3 _target;
        private Vector3 _flightVelocity;
        private float _flightGravity;
        /// <summary>
        /// 弾道の積算誤差で事前検証と実行位置がずれないよう保持する踏み切り位置です。
        /// </summary>
        private Vector3 _flightStart;
        private int _legIndex;
        private float _flightElapsed;
        private float _speed;
        private float _travelled;
        private float _length;
        private float _planningSpeed;
        private float _jumpClearance;
        private bool _airborne;
        private bool _interrupted;
        private bool _prepared;
        private float _walkReplanCooldown;

        /// <summary>
        /// 落下が縁に阻まれたとき、近傍の足場を再探索するまでの残り時間です。
        /// </summary>
        private float _ledgeProbeCooldown;

        /// <summary>
        /// 座標丸めで過不足が生じた歩行距離を次の更新へ持ち越します。
        /// </summary>
        private float _walkDistanceRemainder;

        public Vector3 Position => _feet + Vector3.up * _footOffset;
        public Vector3 Target => _target + Vector3.up * _footOffset;
        public Vector3 Velocity => _velocity;
        internal Vector3 SnapshotVelocity => _airborne && !_interrupted
            ? _flightVelocity + Vector3.down * (_flightGravity * _flightElapsed)
            : _velocity;
        public bool IsAirborne => _airborne;
        internal bool IsFollowingJump => _airborne && !_interrupted;
        public bool WasReplanRejected { get; private set; }
        public float CurrentGravity => _airborne && _flightGravity > 0.0f ? _flightGravity : _settings.Gravity;
        public Vector3 LandingPosition => (_airborne && _legIndex < _legs.Count ? _legs[_legIndex].Target : _feet)
            + Vector3.up * _footOffset;
        public bool IsPrepared => _prepared;
        public bool IsComplete => _prepared && _legIndex >= _legs.Count && !_airborne && !_interrupted;
        public float Progress => IsComplete ? 1.0f : Mathf.Clamp01(_travelled / Mathf.Max(0.001f, _length));

        /// <summary>
        /// 物理問い合わせを追加せず、準備済みの歩行区間上で短時間後の移動量を見積もります。
        /// </summary>
        internal bool TryPredictWalk(float seconds, float speed, out Vector3 displacement, bool requireCompletePrediction = false)
        {
            displacement = Vector3.zero;
            if (!_prepared || _airborne || _interrupted || seconds <= 0.0f || speed <= 0.0f)
            {
                return false;
            }

            float finalSpeed = Mathf.MoveTowards(_speed, speed, _settings.Acceleration * seconds);
            float distance = Mathf.Max(_speed, finalSpeed) * seconds;
            Vector3 position = _feet;
            for (int index = _legIndex; index < _legs.Count && !_legs[index].IsJump && distance > 0.0f; index++)
            {
                Vector3 target = _legs[index].Target;
                float length = Vector3.ProjectOnPlane(target - position, Vector3.up).magnitude;
                if (length > distance)
                {
                    position = Vector3.Lerp(position, target, distance / length);
                    distance = 0.0f;
                    break;
                }

                position = target;
                distance -= length;
            }

            displacement = position - _feet;
            return (!requireCompletePrediction || distance <= 0.0f) && displacement.sqrMagnitude > 0.000001f;
        }

        /// <summary>
        /// 接地中の速度だけを落とし、発射後に同じ移動計画を継続できるようにします。
        /// </summary>
        internal void PauseWalk()
        {
            _speed = 0.0f;
            _velocity = Vector3.zero;
            _walkDistanceRemainder = 0.0f;
        }

        /// <summary>
        /// 近接攻撃の踏み込みを、同じ高さの足場が続き身体が通れる位置までに制限します。
        /// </summary>
        internal Vector3 LimitGroundedLunge(Vector3 rootPosition, Vector3 targetPosition)
        {
            Vector3 verticalOffset = Vector3.up * _footOffset;
            Vector3 from = rootPosition - verticalOffset;
            Vector3 target = targetPosition - verticalOffset;
            float distance = Vector3.Distance(from, target);
            if (distance <= 0.0001f)
            {
                return rootPosition;
            }

            float tolerance = _settings.Skin * 3.0f;
            float spacing = Mathf.Min(_settings.SampleSpacing, _settings.Radius * 0.5f);
            int samples = Mathf.CeilToInt(distance / spacing);
            Vector3 previous = from;
            for (int index = 1; index <= samples; index++)
            {
                Vector3 step = Vector3.Lerp(from, target, index / (float)samples);
                if (!_terrain.TryGround(step, tolerance, tolerance, out Vector3 support) ||
                    Mathf.Abs(step.y - support.y) > tolerance || !_terrain.CanSweep(previous, step))
                {
                    break;
                }

                previous = step;
            }

            return previous + verticalOffset;
        }

        public MicroTraversalMotor(MicroTraversalSettings settings, Transform owner, float footOffset, float maximumStandingOffset = float.PositiveInfinity)
        {
            _settings = settings ?? throw new System.ArgumentNullException(nameof(settings));
            _footOffset = Mathf.Max(0.0f, footOffset);
            _terrain = new MicroTerrainQuery(settings, owner, footOffset, maximumStandingOffset);
            _planner = new MicroTraversalPlanner(settings, _terrain);
        }

        /// <summary>
        /// 水平位置から実際に立てる地形の最上面を取得し、入力の高さを使用しません。
        /// </summary>
        public bool TryProject(Vector3 rootPosition, out Vector3 surfacePosition)
        {
            surfacePosition = rootPosition;
            if (!_terrain.TryStandingSurface(rootPosition, out Vector3 feet) ||
                !_terrain.IsClear(feet))
            {
                return false;
            }

            surfacePosition = feet + Vector3.up * _footOffset;
            return true;
        }

        /// <summary>
        /// 地形と通過空間を検証し、成功した場合だけ次の1マスの移動を準備します。
        /// </summary>
        public bool TryPrepare(Vector3 rootPosition, Vector3 targetPosition, Vector3 incomingVelocity,
            float speed, float jumpClearance)
        {
            return TryPreparePlan(rootPosition, targetPosition, incomingVelocity, speed, jumpClearance, allowRetreat: false);
        }

        /// <summary>
        /// 通常の地形計画に加え、踏み切りに必要な距離を確保するための後退を試します。
        /// </summary>
        public bool TryPrepareWithRecovery(Vector3 rootPosition, Vector3 targetPosition, Vector3 incomingVelocity,
            float speed, float jumpClearance)
        {
            return TryPreparePlan(rootPosition, targetPosition, incomingVelocity, speed, jumpClearance, allowRetreat: true);
        }

        /// <summary>
        /// 現在の実行状態を変更せず、マス間を安全に通過できるか調べます。
        /// </summary>
        internal bool CanTraverse(Vector3 rootPosition, Vector3 targetPosition, float speed, float jumpClearance)
        {
            return TryBuildPlan(rootPosition, targetPosition, Vector3.zero, speed, jumpClearance,
                allowRetreat: true, out _, out _);
        }

        /// <summary>
        /// 出発点と着地点を接地面へ合わせ、通過可能な計画を確定します。
        /// </summary>
        private bool TryPreparePlan(Vector3 rootPosition, Vector3 targetPosition, Vector3 incomingVelocity,
            float speed, float jumpClearance, bool allowRetreat)
        {
            if (!TryBuildPlan(rootPosition, targetPosition, incomingVelocity, speed, jumpClearance,
                allowRetreat, out Vector3 grounded, out bool usedRetreat))
            {
                return false;
            }

            if (usedRetreat)
            {
                incomingVelocity = Vector3.zero;
            }

            _legs.Clear();
            _legs.AddRange(_replacementLegs);
            _feet = grounded;
            _target = _legs[_legs.Count - 1].Target;
            _velocity = incomingVelocity;
            _speed = Mathf.Min(Vector3.ProjectOnPlane(incomingVelocity, Vector3.up).magnitude, Mathf.Max(0.0f, speed));
            _planningSpeed = Mathf.Max(0.1f, speed);
            _jumpClearance = jumpClearance;
            ResetPlan();
            return true;
        }

        /// <summary>
        /// 接地と通過空間を検証し、一時バッファに地形移動計画を作成します。
        /// </summary>
        private bool TryBuildPlan(Vector3 rootPosition, Vector3 targetPosition, Vector3 incomingVelocity,
            float speed, float jumpClearance, bool allowRetreat, out Vector3 grounded, out bool usedRetreat)
        {
            usedRetreat = false;
            Vector3 from = rootPosition - Vector3.up * _footOffset;
            Vector3 target = targetPosition - Vector3.up * _footOffset;
            if (!_terrain.TryGround(from, _terrain.StepHeight + 0.2f, _settings.MaximumDrop, out grounded) ||
                Mathf.Abs(grounded.y - from.y) > _terrain.StepHeight + 0.2f || !_terrain.IsClear(grounded) ||
                !_terrain.TrySurface(target, out target))
            {
                return false;
            }

            if (!_planner.TryBuild(grounded, target, incomingVelocity, speed, jumpClearance, _replacementLegs))
            {
                if (!allowRetreat || !TryBuildRetreat(grounded, target, speed, jumpClearance))
                {
                    return false;
                }

                usedRetreat = true;
            }

            return true;
        }

        /// <summary>
        /// 現在速度に基づく到着見込みを返し、到着未確定のまま論理マスが進むことを防ぎます。
        /// </summary>
        public float GetSecondsToArrival(float speed, float jumpSpeedMultiplier = 1.0f)
        {
            if (IsComplete)
            {
                return 0.0f;
            }

            if (!_prepared || _interrupted || speed <= 0.0f || float.IsNaN(speed) || float.IsInfinity(speed))
            {
                return float.PositiveInfinity;
            }

            float seconds = 0.0f;
            jumpSpeedMultiplier = ResolveJumpSpeedMultiplier(jumpSpeedMultiplier);
            Vector3 point = _feet;
            for (int index = _legIndex; index < _legs.Count; index++)
            {
                MicroTraversalLeg leg = _legs[index];
                seconds += leg.IsJump
                    ? Mathf.Max(0.0f, leg.FlightTime - (index == _legIndex ? _flightElapsed : 0.0f)) / jumpSpeedMultiplier
                    : Vector3.ProjectOnPlane(leg.Target - point, Vector3.up).magnitude / Mathf.Max(0.0001f, speed);
                point = leg.Target;
            }

            return Mathf.Max(0.0001f, seconds);
        }

        /// <summary>
        /// 小さな時間刻みで加速・接地・掃引・重力を更新します。
        /// </summary>
        /// <param name="finishJumpWhileLocked">
        /// 攻撃硬直の場合、すでに開始した跳躍は着地まで継続します。
        /// </param>
        public void Advance(float seconds, float speed, bool movementLocked, float jumpSpeedMultiplier = 1.0f,
            bool finishJumpWhileLocked = false)
        {
            WasReplanRejected = false;
            if (!_prepared || seconds <= 0.0f || float.IsNaN(seconds) || float.IsInfinity(seconds))
            {
                return;
            }

            speed = float.IsNaN(speed) || float.IsInfinity(speed) ? 0.0f : Mathf.Max(0.0f, speed);
            jumpSpeedMultiplier = ResolveJumpSpeedMultiplier(jumpSpeedMultiplier);
            float remaining = seconds;
            for (int iteration = 0; iteration < 2048 && remaining > 0.000001f && !IsComplete; iteration++)
            {
                float step = Mathf.Min(remaining, 1.0f / 120.0f);
                Vector3 previous = _feet;
                if (movementLocked && !_airborne && !_interrupted)
                {
                    PauseWalk();
                    return;
                }

                if (_interrupted || (movementLocked && !finishJumpWhileLocked))
                {
                    AdvanceInterrupted(step, movementLocked);
                }
                else if (_legIndex < _legs.Count && _legs[_legIndex].IsJump)
                {
                    step = Mathf.Min(step, 1.0f / (120.0f * jumpSpeedMultiplier));
                    AdvanceJump(step, speed, jumpSpeedMultiplier);
                }
                else
                {
                    AdvanceWalk(step, speed);
                }

                _travelled += Vector3.Distance(previous, _feet);
                remaining -= step;
            }
        }

        /// <summary>
        /// 不正な倍率では通常のジャンプ時間を使います。
        /// </summary>
        private static float ResolveJumpSpeedMultiplier(float multiplier)
        {
            return multiplier >= 1.0f && !float.IsInfinity(multiplier) ? multiplier : 1.0f;
        }

        /// <summary>
        /// 現在の速度から接地面上の目標へ進み、小段差と動的な障害物を確認します。
        /// </summary>
        /// <remarks>
        /// 歩行の距離と到着判定には水平座標を使用し、高さは毎回の接地結果へ追従します。
        /// 計画時の高さへ近づくために水平移動が縮小し続けることを防ぎます。
        /// </remarks>
        private void AdvanceWalk(float seconds, float speed)
        {
            _speed = Mathf.MoveTowards(_speed, speed, _settings.Acceleration * seconds);
            Vector3 previous = _feet;
            float remainingDistance = _speed * seconds + _walkDistanceRemainder;
            _walkDistanceRemainder = 0.0f;
            if (remainingDistance <= 0.0f)
            {
                _walkDistanceRemainder = remainingDistance;
                _velocity = Vector3.zero;
                return;
            }

            while (_legIndex < _legs.Count && !_legs[_legIndex].IsJump && remainingDistance > 0.0f)
            {
                Vector3 target = _legs[_legIndex].Target;
                Vector3 horizontalTarget = new Vector3(target.x, _feet.y, target.z);
                float distance = Vector3.Distance(_feet, horizontalTarget);
                Vector3 candidate = Vector3.MoveTowards(_feet, horizontalTarget, remainingDistance);
                if (candidate.Equals(_feet) && distance > 0.0f)
                {
                    _walkDistanceRemainder = remainingDistance;
                    break;
                }

                if (!_terrain.TryGround(candidate, _terrain.StepHeight + 0.2f, _terrain.StepHeight + 0.2f, out Vector3 grounded))
                {
                    HandleMissingWalkGround(seconds);
                    return;
                }

                if (!_terrain.CanWalk(_feet, grounded))
                {
                    _speed = 0.0f;
                    _velocity = Vector3.zero;
                    TryReplanBlockedWalk(seconds);
                    return;
                }

                _walkReplanCooldown = 0.0f;
                float actualDistance = Vector3.Distance(_feet, candidate);
                _feet = grounded;
                if (candidate.x == target.x && candidate.z == target.z)
                {
                    remainingDistance = Mathf.Max(0.0f, remainingDistance - distance);
                    _legIndex++;
                }
                else
                {
                    _walkDistanceRemainder = remainingDistance - actualDistance;
                    break;
                }
            }

            _velocity = (_feet - previous) / seconds;
        }

        /// <summary>
        /// 次の接地点がない場合、足元の支持を確認して再計画し、支持も失った場合だけ落下します。
        /// </summary>
        private void HandleMissingWalkGround(float seconds)
        {
            _speed = 0.0f;
            _velocity = Vector3.zero;
            if (_terrain.TryGround(_feet, _terrain.StepHeight + 0.2f, _terrain.StepHeight + 0.2f, out Vector3 support))
            {
                _feet = support;
                TryReplanBlockedWalk(seconds);
                return;
            }

            _interrupted = true;
            _flightGravity = _settings.Gravity;
            _airborne = true;
        }

        /// <summary>
        /// 移動開始後に壁が現れた場合も、現在位置から一定間隔で通過可能な迂回を探します。
        /// </summary>
        private void TryReplanBlockedWalk(float seconds)
        {
            _walkReplanCooldown -= seconds;
            if (_walkReplanCooldown > 0.0f)
            {
                return;
            }

            _walkReplanCooldown = 0.25f;
            if (!_planner.TryBuild(_feet, _target, Vector3.zero, _planningSpeed, _jumpClearance, _replacementLegs) &&
                !TryBuildRetreat(_feet, _target, _planningSpeed, _jumpClearance))
            {
                WasReplanRejected = true;
                return;
            }

            _legs.Clear();
            _legs.AddRange(_replacementLegs);
            ResetPlan();
        }

        /// <summary>
        /// 壁に近すぎて跳べない場合は、安全に少し下がる歩行区間と跳躍を組み合わせます。
        /// </summary>
        private bool TryBuildRetreat(Vector3 from, Vector3 target, float speed, float jumpClearance)
        {
            Vector3 backward = Vector3.ProjectOnPlane(from - target, Vector3.up).normalized;
            int attempts = Mathf.CeilToInt(_settings.MaximumRouteDeviation / 0.75f);
            for (int index = 1; index <= attempts; index++)
            {
                float distance = Mathf.Min(index * 0.75f, _settings.MaximumRouteDeviation);
                Vector3 expected = from + backward * distance;
                if (!_terrain.TryGround(expected, _terrain.StepHeight + 0.2f, _terrain.StepHeight + 0.2f, out Vector3 takeoff) ||
                    !_terrain.CanWalk(from, takeoff) ||
                    !_planner.TryBuild(takeoff, target, Vector3.zero, speed, jumpClearance, _replacementLegs))
                {
                    continue;
                }

                _replacementLegs.Insert(0, new MicroTraversalLeg(takeoff, Vector3.zero, 0.0f));
                return true;
            }

            return false;
        }

        /// <summary>
        /// 自動ジャンプを初速度と重力で積分し、頭上と壁への接触を確認します。
        /// </summary>
        /// <remarks>
        /// 倍率は検証済み軌道上の経過時間だけに適用し、到達位置と最高点を維持します。
        /// ホスト交代時は通常時間での速度と重力から残りの軌道を再構築します。
        /// </remarks>
        private void AdvanceJump(float seconds, float speed, float jumpSpeedMultiplier)
        {
            MicroTraversalLeg leg = _legs[_legIndex];
            if (!_airborne)
            {
                if (speed <= 0.0f)
                {
                    _velocity = Vector3.zero;
                    return;
                }

                _airborne = true;
                _flightVelocity = leg.LaunchVelocity;
                _flightGravity = leg.FlightGravity;
                _flightStart = _feet;
                _flightElapsed = 0.0f;
            }

            float delta = Mathf.Min(seconds * jumpSpeedMultiplier, leg.FlightTime - _flightElapsed);
            Vector3 velocity = SnapshotVelocity * jumpSpeedMultiplier;
            float elapsed = _flightElapsed + delta;
            bool isLanding = elapsed >= leg.FlightTime - 0.00001f;
            Vector3 candidate = isLanding ? leg.Target : _flightStart + _flightVelocity * elapsed +
                Vector3.down * (0.5f * _flightGravity * elapsed * elapsed);
            if (!_terrain.CanSweep(_feet, candidate))
            {
                _interrupted = true;
                _velocity = Vector3.up * Mathf.Min(0.0f, velocity.y);
                _speed = 0.0f;
                return;
            }

            _feet = candidate;
            _flightElapsed += delta;
            _velocity = SnapshotVelocity * jumpSpeedMultiplier;
            if (isLanding)
            {
                _airborne = false;
                _flightElapsed = 0.0f;
                _speed = Vector3.ProjectOnPlane(_velocity, Vector3.up).magnitude;
                _legIndex++;
            }
        }

        /// <summary>
        /// 移動硬直中は水平移動を止めて落下し、解除後は現在地から経路を再検証します。
        /// </summary>
        private void AdvanceInterrupted(float seconds, bool locked)
        {
            _speed = 0.0f;
            float fallSpeed = Mathf.Min(0.0f, _velocity.y);
            float gravity = CurrentGravity;
            Vector3 candidate = _feet + Vector3.up * (fallSpeed * seconds - 0.5f * gravity * seconds * seconds);
            float distance = _feet.y - candidate.y;
            if (_terrain.TryGround(_feet, 0.1f, Mathf.Max(0.2f, distance + 0.1f), out Vector3 ground) &&
                ground.y <= _feet.y + 0.1f && _terrain.CanSweep(_feet, ground))
            {
                _feet = ground;
                _velocity = Vector3.zero;
                _airborne = false;
                if (!locked && _interrupted)
                {
                    TryReplanBlockedWalk(seconds);
                }
            }
            else if (_terrain.CanSweep(_feet, candidate))
            {
                _feet = candidate;
                _velocity = new Vector3(0.0f, fallSpeed - gravity * seconds, 0.0f);
                _airborne = true;
            }
            else
            {
                _velocity = Vector3.zero;
                _airborne = true;
                _ledgeProbeCooldown -= seconds;
                if (_ledgeProbeCooldown <= 0.0f)
                {
                    _ledgeProbeCooldown = 0.1f;
                    TrySettleAtLedge();
                }
            }

            if (locked)
            {
                _interrupted = true;
            }
        }

        /// <summary>
        /// 真下への落下が屋根や壁の縁に阻まれたときだけ、近くの同じ高さの足場へ接地します。
        /// </summary>
        private void TrySettleAtLedge()
        {
            float radius = _settings.Radius;
            float tolerance = _settings.Skin * 3.0f + 0.1f;
            for (int ring = 1; ring <= 2; ring++)
            {
                float offset = radius * ring * 0.5f;
                for (int index = 0; index < 8; index++)
                {
                    float angle = index * Mathf.PI / 4.0f;
                    Vector3 expected = _feet + new Vector3(Mathf.Cos(angle), 0.0f, Mathf.Sin(angle)) * offset;
                    if (!_terrain.TryGround(expected, tolerance, tolerance, out Vector3 ground) ||
                        Mathf.Abs(ground.y - _feet.y) > tolerance || !_terrain.CanSweep(_feet, ground))
                    {
                        continue;
                    }

                    _feet = ground;
                    _airborne = false;
                    return;
                }
            }
        }

        /// <summary>
        /// ホスト交代時に最後の身体位置と速度から未到着の移動を再構築します。
        /// </summary>
        public bool Restore(Vector3 position, Vector3 target, Vector3 velocity, bool airborne, float speed, float clearance,
            Vector3 landingPosition, float gravity)
        {
            if (!airborne)
            {
                return TryPrepare(position, target, velocity, speed, clearance);
            }

            _feet = position - Vector3.up * _footOffset;
            _flightGravity = gravity > 0.0f && !float.IsNaN(gravity) && !float.IsInfinity(gravity) ? gravity : _settings.Gravity;
            _target = target - Vector3.up * _footOffset;
            Vector3 landing = landingPosition - Vector3.up * _footOffset;
            float discriminant = velocity.y * velocity.y + 2.0f * _flightGravity * (_feet.y - landing.y);
            float duration = discriminant >= 0.0f ? (velocity.y + Mathf.Sqrt(discriminant)) / _flightGravity : 0.0f;
            if (!(duration > 0.001f) || !_terrain.IsClear(landing))
            {
                ResumeInterruptedFlight(velocity, speed, clearance);
                return true;
            }

            _legs.Clear();
            _legs.Add(new MicroTraversalLeg(landing, velocity, duration, _flightGravity));
            if (Vector3.Distance(landing, _target) > 0.01f)
            {
                if (!_planner.TryBuild(landing, _target, velocity, speed, clearance, _replacementLegs))
                {
                    ResumeInterruptedFlight(velocity, speed, clearance);
                    return true;
                }

                _legs.AddRange(_replacementLegs);
            }

            _velocity = velocity;
            _planningSpeed = Mathf.Max(0.1f, speed);
            _jumpClearance = clearance;
            ResetPlan();
            _airborne = true;
            _flightVelocity = velocity;
            _flightStart = _feet;
            Vector3 expectedLanding = _feet + velocity * duration + Vector3.down * (0.5f * _flightGravity * duration * duration);
            _interrupted = Vector3.Distance(expectedLanding, landing) > 0.1f;
            return true;
        }

        /// <summary>
        /// 空中の経路を復元できなければ、その場で安全に接地してから経路を再探索します。
        /// </summary>
        private void ResumeInterruptedFlight(Vector3 velocity, float speed, float clearance)
        {
            _legs.Clear();
            _velocity = Vector3.up * Mathf.Min(0.0f, velocity.y);
            _planningSpeed = Mathf.Max(0.1f, speed);
            _jumpClearance = clearance;
            ResetPlan();
            _airborne = true;
            _interrupted = true;
        }

        /// <summary>
        /// 経路を実行していない攻撃硬直中も、共通の接地・重力で落下させます。
        /// </summary>
        public void AdvancePassiveFall(Vector3 rootPosition, float seconds)
        {
            if (seconds <= 0.0f || float.IsNaN(seconds) || float.IsInfinity(seconds))
            {
                return;
            }

            _feet = rootPosition - Vector3.up * _footOffset;
            float remaining = seconds;
            for (int index = 0; index < 2048 && remaining > 0.000001f; index++)
            {
                float step = Mathf.Min(remaining, 1.0f / 120.0f);
                AdvanceInterrupted(step, true);
                remaining -= step;
            }
        }

        /// <summary>
        /// 待機・フェイズ終了・瞬間移動の際に残った移動と速度を破棄します。
        /// </summary>
        public void Reset()
        {
            _prepared = false;
            _flightGravity = 0.0f;
            _airborne = false;
            _interrupted = false;
            _speed = 0.0f;
            _velocity = Vector3.zero;
            _walkReplanCooldown = 0.0f;
            _ledgeProbeCooldown = 0.0f;
            WasReplanRejected = false;
            _walkDistanceRemainder = 0.0f;
            _legs.Clear();
        }

        /// <summary>
        /// 新しい経路の実行位置と進捗を初期化します。
        /// </summary>
        private void ResetPlan()
        {
            _walkDistanceRemainder = 0.0f;
            _legIndex = 0;
            _walkReplanCooldown = 0.0f;
            WasReplanRejected = false;
            _flightElapsed = 0.0f;
            _travelled = 0.0f;
            _length = 0.0f;
            Vector3 previous = _feet;
            foreach (MicroTraversalLeg leg in _legs)
            {
                _length += leg.IsJump ? leg.LaunchVelocity.magnitude * leg.FlightTime : Vector3.Distance(previous, leg.Target);
                previous = leg.Target;
            }

            _airborne = false;
            _interrupted = false;
            _prepared = true;
        }
    }
}
