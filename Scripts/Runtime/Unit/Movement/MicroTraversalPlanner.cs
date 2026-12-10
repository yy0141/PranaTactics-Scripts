using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Unit.Movement
{
    internal readonly struct MicroTraversalLeg
    {
        public readonly Vector3 Target;
        public readonly Vector3 LaunchVelocity;
        public readonly float FlightTime;
        public readonly float FlightGravity;
        public bool IsJump => FlightTime > 0.0f;

        public MicroTraversalLeg(Vector3 target, Vector3 launchVelocity, float flightTime, float flightGravity = 0.0f)
        {
            Target = target;
            LaunchVelocity = launchVelocity;
            FlightTime = flightTime;
            FlightGravity = flightGravity;
        }
    }

    /// <summary>
    /// 指定したマス間の狭い通路を地形へ投影し、歩行と自動ジャンプの通過計画を作成します。
    /// </summary>
    internal sealed class MicroTraversalPlanner
    {
        /// <summary>
        /// 障害物の手前で確保したい踏み切り距離の基準です。
        /// </summary>
        private const float k_MinimumTakeoffLead = 1.5f;

        /// <summary>
        /// 上り段差の高さに応じて踏み切り位置を手前に移す割合です。
        /// </summary>
        private const float k_TakeoffLeadPerRise = 0.12f;

        /// <summary>
        /// 着地側にも水平距離を残すため、踏み切り距離に割ける最大跳躍距離の割合です。
        /// </summary>
        private const float k_TakeoffLeadFraction = 0.45f;

        private readonly MicroTraversalSettings _settings;
        private readonly MicroTerrainQuery _terrain;
        private readonly List<Vector3?> _surfaces = new();
        private readonly MicroTraversalDetour _detour;

        public MicroTraversalPlanner(MicroTraversalSettings settings, MicroTerrainQuery terrain)
        {
            _settings = settings;
            _terrain = terrain;
            _detour = new MicroTraversalDetour(settings, terrain, this);
        }

        /// <summary>
        /// 壁・頭上・足場の事前確認がすべて成功した場合だけ移動計画を返します。
        /// </summary>
        /// <remarks>
        /// 登りと隙間では、直前の歩行区間に余裕があれば手前で踏み切ります。
        /// 段差の高さや障害物に応じて、同じ歩行区間内の踏み切り候補を検証します。
        /// </remarks>
        public bool TryBuild(Vector3 from, Vector3 target, Vector3 incoming, float speed, float jumpClearance,
            List<MicroTraversalLeg> legs)
        {
            if (TryBuildDirect(from, target, incoming, speed, jumpClearance, legs) ||
                _detour.TryBuild(from, target, speed, jumpClearance, legs))
            {
                return true;
            }

            int attempts = Mathf.CeilToInt(_settings.MaximumRouteDeviation / 0.75f);
            for (int index = 1; index <= attempts; index++)
            {
                float offset = Mathf.Min(index * 0.75f, _settings.MaximumRouteDeviation);
                if (TryBuildDirect(from, target, target - from, speed, jumpClearance, legs, offset) ||
                    TryBuildDirect(from, target, target - from, speed, jumpClearance, legs, -offset))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 迂回探索を呼ばず、指定された区間上の歩行と跳躍を検証します。
        /// </summary>
        internal bool TryBuildDirect(Vector3 from, Vector3 target, Vector3 incoming, float speed, float jumpClearance,
            List<MicroTraversalLeg> legs, float lateralOffset = 0.0f)
        {
            legs.Clear();
            _surfaces.Clear();
            float distance = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(target.x, target.z));
            int count = Mathf.Clamp(Mathf.CeilToInt(distance / _settings.SampleSpacing), 1, 512);
            Vector3 forward = Vector3.ProjectOnPlane(target - from, Vector3.up).normalized;
            Vector3 tangent = Vector3.ProjectOnPlane(incoming, Vector3.up).normalized;
            if (Vector3.Dot(tangent, forward) < 0.0f)
            {
                tangent = forward;
            }

            float corner = Mathf.Min(_settings.CornerRadius, distance * 0.15f);
            Vector3 control = from + tangent * corner;
            _surfaces.Add(from);
            for (int index = 1; index <= count; index++)
            {
                float progress = index / (float)count;
                Vector3 expected = Quadratic(from, control, target, progress);
                float envelope = 16.0f * progress * progress * (1.0f - progress) * (1.0f - progress);
                expected += Vector3.Cross(Vector3.up, forward) * (lateralOffset * envelope);
                expected.y = Mathf.Lerp(from.y, target.y, progress);
                if (_terrain.TrySurface(expected, out Vector3 point))
                {
                    _surfaces.Add(point);
                }
                else
                {
                    _surfaces.Add(null);
                }
            }

            if (!_surfaces[count].HasValue)
            {
                return false;
            }

            int current = 0;
            while (current < count)
            {
                Vector3 start = _surfaces[current].Value;
                Vector3? next = _surfaces[current + 1];
                if (next.HasValue && Mathf.Abs(next.Value.y - start.y) <= _terrain.StepHeight + _settings.Skin * 3.0f &&
                    _terrain.CanWalk(start, next.Value))
                {
                    legs.Add(new MicroTraversalLeg(next.Value, Vector3.zero, 0.0f));
                    current++;
                    continue;
                }

                if (!TryAppendJump(current, speed, jumpClearance, legs, out int landing))
                {
                    legs.Clear();
                    return false;
                }

                current = landing;
            }

            return legs.Count > 0;
        }

        /// <summary>
        /// 手前の踏み切りを優先し、通過できる弾道が見つかった時点で助走区間を確定します。
        /// </summary>
        private bool TryAppendJump(int obstacle, float speed, float jumpClearance, List<MicroTraversalLeg> legs,
            out int landing)
        {
            Vector3 edge = _surfaces[obstacle].Value;
            float clearance = _settings.Radius * 2.0f + _settings.Skin * 3.0f;
            int firstLanding = obstacle + 1;
            while (firstLanding < _surfaces.Count - 1 && !IsLandingCandidate(firstLanding, edge, clearance))
            {
                firstLanding++;
            }

            float rise = _surfaces[firstLanding].Value.y - edge.y;
            float desiredLead = rise < -_terrain.StepHeight ? 0.0f : Mathf.Min(_settings.MaximumJumpDistance * k_TakeoffLeadFraction,
                Mathf.Max(clearance, k_MinimumTakeoffLead + Mathf.Max(0.0f, rise) * k_TakeoffLeadPerRise));
            int preferred = obstacle;
            int earliest = obstacle;
            for (int legIndex = legs.Count - 1; legIndex >= 0 && !legs[legIndex].IsJump; legIndex--)
            {
                int candidate = earliest - 1;
                float lead = PlanarDistance(_surfaces[candidate].Value, edge);
                if (lead > _settings.MaximumJumpDistance)
                {
                    break;
                }

                earliest = candidate;
                if (lead <= desiredLead)
                {
                    preferred = candidate;
                }
            }

            float minimumRoofLanding = Mathf.Min(edge.y, _surfaces[_surfaces.Count - 1].Value.y) - _terrain.StepHeight;
            if (!TrySelectJump(edge, firstLanding, obstacle, preferred, earliest, speed, jumpClearance, clearance,
                    minimumRoofLanding, out int takeoff, out landing, out MicroTraversalLeg jump) &&
                !TrySelectJump(edge, firstLanding, obstacle, preferred, earliest, speed, jumpClearance, clearance,
                    float.NegativeInfinity, out takeoff, out landing, out jump))
            {
                return false;
            }

            int walkLegsToRemove = obstacle - takeoff;
            legs.RemoveRange(legs.Count - walkLegsToRemove, walkLegsToRemove);
            legs.Add(jump);
            return true;
        }

        /// <summary>
        /// 踏み切り候補を順に試し、指定した高さ以上の足場に着地できる軌道を探します。
        /// </summary>
        private bool TrySelectJump(Vector3 edge, int firstLanding, int obstacle, int preferred, int earliest,
            float speed, float jumpClearance, float landingClearance, float minimumHeight,
            out int takeoff, out int landing, out MicroTraversalLeg jump)
        {
            for (int offset = 0; offset <= obstacle - earliest; offset++)
            {
                takeoff = preferred + offset;
                if (takeoff > obstacle)
                {
                    takeoff = preferred - (takeoff - obstacle);
                }

                Vector3 start = _surfaces[takeoff].Value;
                for (landing = firstLanding; landing < _surfaces.Count; landing++)
                {
                    if (_surfaces[landing] is Vector3 end && end.y >= minimumHeight &&
                        IsLandingCandidate(landing, edge, landingClearance) &&
                        TryJump(start, end, speed, jumpClearance, out jump))
                    {
                        return true;
                    }
                }
            }

            takeoff = obstacle;
            landing = obstacle;
            jump = default;
            return false;
        }

        /// <summary>
        /// 障害物の近すぎる点を除外し、経路の終点は距離に関わらず検証します。
        /// </summary>
        private bool IsLandingCandidate(int index, Vector3 edge, float clearance)
        {
            return _surfaces[index] is Vector3 point &&
                (index == _surfaces.Count - 1 || PlanarDistance(point, edge) >= clearance);
        }

        /// <summary>
        /// 通常の弾道が軒や屋上の縁に触れる場合は、同じ踏み切りと着地の間で高い弾道も検証します。
        /// </summary>
        private bool TryJump(Vector3 start, Vector3 end, float speed, float clearance, out MicroTraversalLeg leg)
        {
            leg = default;
            float distance = PlanarDistance(start, end);
            float rise = end.y - start.y;
            if (rise > _settings.MaximumJumpHeight || -rise > _settings.MaximumDrop ||
                distance > _settings.MaximumJumpDistance || !_terrain.IsClear(end))
            {
                return false;
            }

            float maximumApex = start.y + _settings.MaximumJumpHeight;
            float apex = Mathf.Min(Mathf.Max(start.y, end.y) + Mathf.Max(0.3f, clearance), maximumApex);
            float horizontalDuration = distance / Mathf.Max(0.1f, speed);
            if (TryBuildJumpArc(start, end, apex, horizontalDuration, out leg))
            {
                return true;
            }

            float heightDifference = Mathf.Abs(rise);
            float higherApex = Mathf.Min(apex + Mathf.Clamp(heightDifference * 0.15f, 1.5f, 6.0f), maximumApex);
            if (higherApex > apex && TryBuildJumpArc(start, end, higherApex, horizontalDuration, out leg))
            {
                return true;
            }

            float highestApex = Mathf.Min(apex + Mathf.Clamp(heightDifference * 0.55f, 3.0f, 20.0f), maximumApex);
            return highestApex > higherApex && TryBuildJumpArc(start, end, highestApex, horizontalDuration, out leg);
        }

        /// <summary>
        /// 指定した頂点高から軌道を作り、踏み切りから着地まで身体を掃引して検証します。
        /// </summary>
        private bool TryBuildJumpArc(Vector3 start, Vector3 end, float apex, float horizontalDuration,
            out MicroTraversalLeg leg)
        {
            leg = default;
            if (apex <= end.y + _settings.Skin)
            {
                return false;
            }

            float rise = end.y - start.y;
            float verticalSpeed = Mathf.Sqrt(2.0f * _settings.Gravity * (apex - start.y));
            float duration = verticalSpeed / _settings.Gravity + Mathf.Sqrt(2.0f * (apex - end.y) / _settings.Gravity);
            duration = Mathf.Max(duration, horizontalDuration);
            verticalSpeed = (rise + 0.5f * _settings.Gravity * duration * duration) / duration;
            float gravity = _settings.Gravity;
            float adjustedDuration = _settings.GetJumpDuration(rise, duration, horizontalDuration);
            float timeScale = duration / adjustedDuration;
            gravity *= timeScale * timeScale;
            verticalSpeed *= timeScale;
            duration = adjustedDuration;
            if (duration <= 0.01f || verticalSpeed < 0.0f ||
                verticalSpeed * verticalSpeed / (2.0f * gravity) > _settings.MaximumJumpHeight)
            {
                return false;
            }

            Vector3 velocity = Vector3.ProjectOnPlane(end - start, Vector3.up) / duration + Vector3.up * verticalSpeed;
            Vector3 previous = start;
            int samples = Mathf.CeilToInt(duration / 0.016f);
            for (int index = 1; index <= samples; index++)
            {
                float time = duration * index / samples;
                Vector3 point = index == samples
                    ? end
                    : start + velocity * time + Vector3.down * (0.5f * gravity * time * time);
                if (!_terrain.CanSweep(previous, point))
                {
                    return false;
                }

                previous = point;
            }

            leg = new MicroTraversalLeg(end, velocity, duration, gravity);
            return true;
        }

        /// <summary>
        /// 地形へ投影する前の曲がり角を、経路近傍に収まる二次曲線で補間します。
        /// </summary>
        private static Vector3 Quadratic(Vector3 start, Vector3 control, Vector3 end, float progress)
        {
            float inverse = 1.0f - progress;
            return inverse * inverse * start + 2.0f * inverse * progress * control + progress * progress * end;
        }

        /// <summary>
        /// 足場間の水平距離を取得します。
        /// </summary>
        private static float PlanarDistance(Vector3 first, Vector3 second)
        {
            return Vector3.ProjectOnPlane(second - first, Vector3.up).magnitude;
        }
    }
}
