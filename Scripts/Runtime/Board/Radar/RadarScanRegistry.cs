using System;
using System.Collections.Generic;

namespace PranaTactics.Board
{
    /// <summary>
    /// 一回の索敵の所有者、チームと残り時間を保持します。
    /// </summary>
    internal sealed class RadarScan
    {
        public string Id { get; }
        public int OwnerId { get; }
        public int TeamId { get; }
        public float Radius { get; }
        public float Duration { get; }
        public float Elapsed { get; private set; }
        public bool IsActive => Elapsed < Duration;

        /// <summary>
        /// ホストが確定した索敵データを保持します。
        /// </summary>
        public RadarScan(string id, int ownerId, int teamId, float radius, float duration)
        {
            Id = id;
            OwnerId = ownerId;
            TeamId = teamId;
            Radius = radius;
            Duration = duration;
        }

        /// <summary>
        /// ゲーム内時間で索敵の経過時間を進めます。
        /// </summary>
        public void Advance(float seconds)
        {
            if (seconds >= 0.0f && !float.IsInfinity(seconds))
            {
                Elapsed = Math.Min(Duration, Elapsed + seconds);
            }
        }

        /// <summary>
        /// 有効時間中に、同じ観測チームへ範囲内の敵だけを公開します。
        /// </summary>
        public bool CanRevealTo(int observerTeamId, int targetTeamId, float deltaX, float deltaZ)
        {
            return IsActive && observerTeamId == TeamId && targetTeamId >= 0 && targetTeamId != TeamId &&
                RadarScanRegistry.Contains(deltaX, deltaZ, Radius);
        }
    }

    /// <summary>
    /// 同一Unitの重複発動、確定通知の再適用と終了済み索敵の復活を防ぎます。
    /// </summary>
    internal sealed class RadarScanRegistry
    {
        /// <summary>
        /// 有効な索敵と受信済みの識別子です。
        /// </summary>
        private readonly Dictionary<string, RadarScan> _scans = new();
        private readonly HashSet<string> _seen = new();

        public IReadOnlyCollection<RadarScan> Scans => _scans.Values;

        /// <summary>
        /// 所有者が索敵を継続中か確認します。
        /// </summary>
        public bool IsActive(int ownerId)
        {
            foreach (RadarScan scan in _scans.Values)
            {
                if (scan.OwnerId == ownerId && scan.IsActive)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 有限の正の半径と時間、および非負の硬直時間か確認します。
        /// </summary>
        public static bool IsValidSetting(float radius, float duration, float recovery)
        {
            return radius > 0.0f && !float.IsInfinity(radius) &&
                duration > 0.0f && !float.IsInfinity(duration) &&
                recovery >= 0.0f && !float.IsInfinity(recovery);
        }

        /// <summary>
        /// 高さを含めず、水平面上の円の境界も索敵範囲に含めます。
        /// </summary>
        public static bool Contains(float deltaX, float deltaZ, float radius)
        {
            return radius > 0.0f && !float.IsInfinity(radius) &&
                (double)deltaX * deltaX + (double)deltaZ * deltaZ <= (double)radius * radius;
        }

        /// <summary>
        /// 未受信の有効な発動だけを登録します。
        /// </summary>
        public bool TryActivate(string id, int ownerId, int teamId, float radius, float duration)
        {
            if (string.IsNullOrWhiteSpace(id) || ownerId < 0 || teamId < 0 ||
                !IsValidSetting(radius, duration, 0.0f) || _seen.Contains(id) || IsActive(ownerId))
            {
                return false;
            }
            _seen.Add(id);
            _scans.Add(id, new RadarScan(id, ownerId, teamId, radius, duration));
            return true;
        }

        /// <summary>
        /// 終了を記録し、遅れて届く発動通知でも復活しないようにします。
        /// </summary>
        public void End(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                _seen.Add(id);
                _scans.Remove(id);
            }
        }

        /// <summary>
        /// シーンの再生成時に索敵と受信履歴を破棄します。
        /// </summary>
        public void Clear()
        {
            _scans.Clear();
            _seen.Clear();
        }
    }
}
