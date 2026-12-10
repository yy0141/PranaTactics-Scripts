using System;
using System.Collections.Generic;

namespace PranaTactics.Board
{
    /// <summary>
    /// 発動元スロット、加速条件と経過時間を保持します。
    /// </summary>
    internal sealed class AccelerationEffect
    {
        public string Id { get; }
        public int OwnerId { get; }
        public bool IsMain { get; }
        public int Slot { get; }
        public float Speed { get; }
        public float MaximumJumpSpeedMultiplier { get; }
        public float Duration { get; }
        public float Recovery { get; }
        public float Elapsed { get; private set; }
        public bool IsActive => Elapsed < Duration;

        /// <summary>
        /// 発動時に確定した値をコピーし、通信データの後の変更から独立させます。
        /// </summary>
        public AccelerationEffect(BoardAccelerationMessage message)
        {
            Id = message.Id;
            OwnerId = message.OwnerId;
            IsMain = message.IsMain;
            Slot = message.Slot;
            Speed = message.Speed;
            MaximumJumpSpeedMultiplier = message.MaximumJumpSpeedMultiplier;
            Duration = message.Duration;
            Recovery = message.Recovery;
        }

        /// <summary>
        /// ゲーム内時間を進め、発動からの有効時間を計測します。
        /// </summary>
        public void Advance(float seconds)
        {
            if (seconds >= 0.0f && !float.IsInfinity(seconds))
            {
                Elapsed = Math.Min(Duration, Elapsed + seconds);
            }
        }

        /// <summary>
        /// 停止入力と被弾の減速を維持し、一時的な移動速度とジャンプ倍率を計算します。
        /// </summary>
        /// <param name="runningSpeed">
        /// ジャンプ倍率の基準にする、歩き入力や被弾で変化する前の通常走行速度です。
        /// </param>
        public float ResolveMovementSpeed(float normalSpeed, float runningSpeed, float hitMultiplier,
            out float jumpSpeedMultiplier)
        {
            float speed = IsActive && normalSpeed > 0.0f && hitMultiplier >= 0.0f && !float.IsInfinity(hitMultiplier)
                ? Speed * hitMultiplier : normalSpeed;
            jumpSpeedMultiplier = speed > normalSpeed
                ? Math.Clamp(speed / Math.Max(0.1f, runningSpeed), 1.0f, MaximumJumpSpeedMultiplier)
                : 1.0f;
            return speed;
        }
    }

    /// <summary>
    /// 同一Unitの重複発動と確定通知の再適用を防ぎ、終了処理を一度だけ受理します。
    /// </summary>
    internal sealed class AccelerationRegistry
    {
        /// <summary>
        /// 加速状態と受信済みの識別子です。
        /// </summary>
        private readonly Dictionary<string, AccelerationEffect> _effects = new();
        private readonly HashSet<string> _seen = new();
        public IReadOnlyCollection<AccelerationEffect> Effects => _effects.Values;

        /// <summary>
        /// 速度と時間が有限で、ジャンプ倍率の上限が1以上か検証します。
        /// </summary>
        public static bool IsValidSetting(float speed, float duration, float recovery, float maximumJumpSpeedMultiplier)
        {
            return speed > 0.0f && !float.IsInfinity(speed) && duration > 0.0f && !float.IsInfinity(duration) &&
                recovery >= 0.0f && !float.IsInfinity(recovery) &&
                maximumJumpSpeedMultiplier >= 1.0f && !float.IsInfinity(maximumJumpSpeedMultiplier);
        }

        /// <summary>
        /// 指定Unitの有効な加速を取得します。
        /// </summary>
        public bool TryGetActive(int ownerId, out AccelerationEffect effect)
        {
            foreach (AccelerationEffect candidate in _effects.Values)
            {
                if (candidate.OwnerId == ownerId && candidate.IsActive)
                {
                    effect = candidate;
                    return true;
                }
            }
            effect = null;
            return false;
        }

        /// <summary>
        /// 中断要求が指す確定済みの発動を取得します。
        /// </summary>
        public bool TryGet(string id, out AccelerationEffect effect)
        {
            effect = null;
            return !string.IsNullOrWhiteSpace(id) && _effects.TryGetValue(id, out effect);
        }

        /// <summary>
        /// 有効で未受信の発動だけを登録します。
        /// </summary>
        public bool TryActivate(BoardAccelerationMessage message)
        {
            if (message == null || string.IsNullOrWhiteSpace(message.Id) || message.OwnerId < 0 || message.Slot < 0 ||
                !IsValidSetting(message.Speed, message.Duration, message.Recovery, message.MaximumJumpSpeedMultiplier) ||
                _seen.Contains(message.Id) ||
                TryGetActive(message.OwnerId, out _))
            {
                return false;
            }
            foreach (AccelerationEffect existing in _effects.Values)
            {
                if (existing.OwnerId == message.OwnerId)
                {
                    return false;
                }
            }
            _seen.Add(message.Id);
            _effects.Add(message.Id, new AccelerationEffect(message));
            return true;
        }

        /// <summary>
        /// 終了を一度だけ受理し、遅延した発動通知でも復活させません。
        /// </summary>
        public bool TryEnd(string id, out AccelerationEffect effect)
        {
            effect = null;
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }
            _seen.Add(id);
            if (!_effects.TryGetValue(id, out effect))
            {
                return false;
            }
            _effects.Remove(id);
            return true;
        }

        /// <summary>
        /// シーン再生成時に効果と履歴を破棄します。
        /// </summary>
        public void Clear()
        {
            _effects.Clear();
            _seen.Clear();
        }
    }
}
