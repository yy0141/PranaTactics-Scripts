using UnityEngine;
using UnityEngine.SceneManagement;

namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// Trigger床と通常の地形コライダーを共通に扱い、足場と身体の通過を調べます。
    /// </summary>
    public sealed class MicroTerrainQuery
    {
        /// <summary>
        /// 検出件数が上限に達した場合は安全側で移動を拒否します。
        /// </summary>
        private readonly RaycastHit[] _hits = new RaycastHit[128];
        private readonly Collider[] _overlaps = new Collider[128];
        private readonly MicroTraversalSettings _settings;
        private readonly Transform _owner;
        private readonly float _bodyHeight;
        private readonly PhysicsScene _physics;

        /// <summary>
        /// 呼び出し元のマス寸法で制限された立ち位置補正の最大距離です。
        /// </summary>
        private readonly float _maximumStandingOffset;

        public float StepHeight => _settings.GetStepHeight(_bodyHeight);

        public MicroTerrainQuery(MicroTraversalSettings settings, Transform owner, float footOffset, float maximumStandingOffset = float.PositiveInfinity)
        {
            _settings = settings ?? throw new System.ArgumentNullException(nameof(settings));
            _owner = owner;
            _physics = owner != null ? owner.gameObject.scene.GetPhysicsScene() : Physics.defaultPhysicsScene;
            _bodyHeight = Mathf.Max(settings.BodyHeight, footOffset * 2.0f);
            _maximumStandingOffset = float.IsNaN(maximumStandingOffset) ? 0.0f : Mathf.Max(0.0f, maximumStandingOffset);
        }

        /// <summary>
        /// 期待する高さに最も近い、立つことのできる足場を取得します。
        /// </summary>
        public bool TryGround(Vector3 expectedFeet, float upward, float downward, out Vector3 feet)
        {
            return TryFindGround(expectedFeet, upward, downward, false, out feet);
        }

        /// <summary>
        /// 指定された水平位置から最上面の実地形を取得し、呼び出し元の高さ情報を使用しません。
        /// </summary>
        /// <remarks>
        /// 屋外の屋根・斜面・階段が対象です。建物下の床やマスの段数へ投影しません。
        /// </remarks>
        public bool TrySurface(Vector3 horizontalPosition, out Vector3 feet)
        {
            horizontalPosition.y = 0.0f;
            return TryFindGround(horizontalPosition, _settings.SurfaceProbeRange, _settings.SurfaceProbeRange, true, out feet);
        }

        /// <summary>
        /// 中心に身体が収まらない場合だけ、同じCollider・面高の範囲で最寄りの立ち位置を探します。
        /// </summary>
        /// <remarks>
        /// 歩行中の接地判定には使わず、目的マスの投影だけに使用します。
        /// 中心で検出した最上面と異なる屋上や、支持面のない位置へは補正しません。
        /// </remarks>
        public bool TryStandingSurface(Vector3 position, out Vector3 feet)
        {
            if (TrySurface(position, out feet))
            {
                return true;
            }
            float radius = Mathf.Min(_settings.StandingSearchRadius, _maximumStandingOffset);
            if (radius <= 0.0f || !TryHighestSupport(position, out RaycastHit support))
            {
                return false;
            }
            for (int ring = 1; ring <= 3; ring++)
            {
                float distance = radius * ring / 3.0f;
                for (int direction = 0; direction < 16; direction++)
                {
                    float angle = direction * Mathf.PI / 8.0f;
                    Vector3 candidate = position + new Vector3(Mathf.Cos(angle), 0.0f, Mathf.Sin(angle)) * distance;
                    if (!TryHighestSupport(candidate, out RaycastHit hit) || hit.collider != support.collider ||
                        Mathf.Abs(hit.point.y - support.point.y) > Mathf.Max(0.1f, _settings.Skin * 4.0f))
                    {
                        continue;
                    }
                    float lift = _settings.Radius * (1.0f / Mathf.Max(0.01f, hit.normal.y) - 1.0f);
                    Vector3 standing = hit.point + Vector3.up * (lift + _settings.Skin * 2.0f);
                    if (IsClear(standing))
                    {
                        feet = standing;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 身体の空間判定と分けて、中心位置が属する最上面を取得します。
        /// </summary>
        private bool TryHighestSupport(Vector3 position, out RaycastHit support)
        {
            support = default;
            position.y = _settings.SurfaceProbeRange;
            int count = _physics.Raycast(position, Vector3.down, _hits, _settings.SurfaceProbeRange * 2.0f,
                _settings.TerrainLayers, QueryTriggerInteraction.Collide);
            if (count == _hits.Length)
            {
                return false;
            }
            bool found = false;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _hits[index];
                if (!IsOwnCollider(hit.collider) && hit.normal.y >= _settings.MinimumGroundNormal &&
                    (!found || hit.point.y > support.point.y))
                {
                    support = hit;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>
        /// 接地維持は現在高に近い面、地形経路の構築は最上面を選んで身体の空間も検証します。
        /// </summary>
        private bool TryFindGround(Vector3 expectedFeet, float upward, float downward, bool highest, out Vector3 feet)
        {
            feet = expectedFeet;
            int count = _physics.Raycast(expectedFeet + Vector3.up * upward, Vector3.down,
                _hits, upward + downward, _settings.TerrainLayers, QueryTriggerInteraction.Collide);
            if (count == _hits.Length)
            {
                return false;
            }

            float closest = float.PositiveInfinity;
            bool found = false;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _hits[index];
                if (IsOwnCollider(hit.collider) || hit.normal.y < _settings.MinimumGroundNormal)
                {
                    continue;
                }

                float distance = highest ? -hit.point.y : Mathf.Abs(hit.point.y - expectedFeet.y);
                if (distance < closest)
                {
                    float lift = _settings.Radius * (1.0f / Mathf.Max(0.01f, hit.normal.y) - 1.0f);
                    Vector3 candidate = hit.point + Vector3.up * (lift + _settings.Skin * 2.0f);
                    if (!TryStand(ref candidate))
                    {
                        continue;
                    }

                    closest = distance;
                    feet = candidate;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// 身体の端が小段差へ触れた場合だけ、足元を段差の上へ持ち上げます。
        /// </summary>
        private bool TryStand(ref Vector3 feet)
        {
            if (IsClear(feet))
            {
                return true;
            }

            float maximumLift = StepHeight + _settings.Skin;
            for (int index = 1; index <= 8; index++)
            {
                Vector3 candidate = feet + Vector3.up * (maximumLift * index / 8.0f);
                if (IsClear(candidate))
                {
                    feet = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 頭上と身体のカプセルを収められるか確認します。
        /// </summary>
        public bool IsClear(Vector3 feet)
        {
            Capsule(feet, out Vector3 bottom, out Vector3 top);
            System.Array.Clear(_overlaps, 0, _overlaps.Length);
            int count = _physics.OverlapCapsule(bottom, top, _settings.Radius, _overlaps,
                _settings.TerrainLayers, QueryTriggerInteraction.Collide);
            if (count == _overlaps.Length)
            {
                return false;
            }

            for (int index = 0; index < count; index++)
            {
                if (!IsOwnCollider(_overlaps[index]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 身体を掃引し、途中の壁と頭上への接触を判定します。
        /// </summary>
        public bool CanSweep(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= 0.0001f)
            {
                return IsClear(to);
            }

            Capsule(from, out Vector3 bottom, out Vector3 top);
            int count = _physics.CapsuleCast(bottom, top, _settings.Radius, delta / distance,
                _hits, distance, _settings.TerrainLayers, QueryTriggerInteraction.Collide);
            if (count == _hits.Length)
            {
                return false;
            }

            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _hits[index];
                if (IsOwnCollider(hit.collider))
                {
                    continue;
                }

                if (hit.normal.y >= _settings.MinimumGroundNormal &&
                    hit.point.y <= Mathf.Max(from.y, to.y) + _settings.Skin)
                {
                    continue;
                }

                return false;
            }

            return IsClear(to);
        }

        /// <summary>
        /// 接地移動と小段差の三方向の通過空間を確認します。
        /// </summary>
        public bool CanWalk(Vector3 from, Vector3 to)
        {
            float spacing = Mathf.Min(_settings.SampleSpacing, _settings.Radius * 0.5f);
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / spacing));
            Vector3 previous = from;
            for (int index = 1; index <= count; index++)
            {
                Vector3 point = to;
                if (index < count &&
                    !TryGround(Vector3.Lerp(from, to, index / (float)count), StepHeight + 0.2f,
                        StepHeight + 0.2f, out point))
                {
                    return false;
                }

                if (!CanWalkSegment(previous, point))
                {
                    return false;
                }

                previous = point;
            }

            return true;
        }

        /// <summary>
        /// 短い歩行区間の支持面の高低差と身体の通過空間を確認します。
        /// </summary>
        private bool CanWalkSegment(Vector3 from, Vector3 to)
        {
            if (!TrySupportHeight(from, out float fromHeight) || !TrySupportHeight(to, out float toHeight) ||
                Mathf.Abs(toHeight - fromHeight) > StepHeight + _settings.Skin * 3.0f)
            {
                return false;
            }

            if (CanSweep(from, to))
            {
                return true;
            }

            float rise = to.y - from.y;
            if (rise < -StepHeight - _settings.Skin * 3.0f || rise > StepHeight + _settings.Skin * 3.0f)
            {
                return false;
            }

            Vector3 lift = Vector3.up * (StepHeight + _settings.Skin * 3.0f);
            return CanSweep(from, from + lift) && CanSweep(from + lift, to + lift) && CanSweep(to + lift, to);
        }

        /// <summary>
        /// 身体の端を持ち上げた補正位置ではなく、足元の実際の面高から段差の上限を判定します。
        /// </summary>
        private bool TrySupportHeight(Vector3 feet, out float height)
        {
            height = feet.y;
            float range = StepHeight + _settings.Skin * 3.0f + 0.1f;
            int count = _physics.Raycast(feet + Vector3.up * range, Vector3.down, _hits, range * 2.0f,
                _settings.TerrainLayers, QueryTriggerInteraction.Collide);
            if (count == _hits.Length)
            {
                return false;
            }

            float closest = float.PositiveInfinity;
            for (int index = 0; index < count; index++)
            {
                RaycastHit hit = _hits[index];
                float distance = Mathf.Abs(hit.point.y - feet.y);
                if (!IsOwnCollider(hit.collider) && hit.normal.y >= _settings.MinimumGroundNormal && distance < closest)
                {
                    height = hit.point.y;
                    closest = distance;
                }
            }

            return !float.IsPositiveInfinity(closest);
        }

        /// <summary>
        /// 足元から身体カプセルの両端を取得します。
        /// </summary>
        private void Capsule(Vector3 feet, out Vector3 bottom, out Vector3 top)
        {
            bottom = feet + Vector3.up * _settings.Radius;
            top = feet + Vector3.up * (_bodyHeight - _settings.Radius);
        }

        /// <summary>
        /// 自分の表示モデルと無効なコライダーを除外します。
        /// </summary>
        private bool IsOwnCollider(Collider collider)
        {
            return collider == null || (_owner != null && collider.transform.IsChildOf(_owner));
        }
    }
}
