using System;
using UnityEngine;

namespace PranaTactics.Prana
{
    public enum AttackerSlashMode
    {
        Dagger,
        Whip,
        Katana
    }

    public readonly struct AttackerSlashShape
    {
        internal const float KatanaWaveStart = 0.34f;
        public AttackerSlashMode Mode { get; }
        public float Reach { get; }
        public float CellSpacing { get; }
        public float Lunge { get; }
        public bool IsMain { get; }

        /// <summary>
        /// 至近距離の対象にも発生直後の斬撃波が届くように、発生位置を保持します。
        /// </summary>
        private readonly float _katanaWaveOrigin;

        /// <summary>
        /// 高さの差を保持して露出した身体へ斬撃を向けます。照準点が生成位置と一致した場合は現在の向きを使います。
        /// </summary>
        public static Vector3 GetAttackDirection(Vector3 origin, Vector3 aimPoint, Vector3 fallbackForward)
        {
            Vector3 direction = aimPoint - origin;
            if (direction.sqrMagnitude > 0.0001f)
            {
                return direction.normalized;
            }

            return fallbackForward.sqrMagnitude > 0.0001f ? fallbackForward.normalized : Vector3.forward;
        }

        /// <summary>
        /// 高さを維持し、対象までの距離によらず最大0.5マスだけ踏み込みます。
        /// </summary>
        public static Vector3 GetLungePosition(Vector3 start, Vector3 target, float cellSpacing)
        {
            if (!IsPositiveFinite(cellSpacing))
            {
                throw new ArgumentOutOfRangeException(nameof(cellSpacing));
            }

            target.y = start.y;
            return Vector3.MoveTowards(start, target, cellSpacing * 0.5f);
        }

        /// <summary>
        /// 発動時の距離で形状を固定し、踏み込みを含む射程を決定します。
        /// </summary>
        public AttackerSlashShape(bool isKatana, float startDistance, float range,
            float cellSpacing, float lunge, bool isMain)
        {
            if (!IsPositiveFinite(range) || !IsPositiveFinite(cellSpacing) ||
                float.IsNaN(startDistance) || float.IsInfinity(startDistance) || startDistance < 0.0f ||
                float.IsNaN(lunge) || float.IsInfinity(lunge))
            {
                throw new ArgumentOutOfRangeException(nameof(range), "斬撃には有限の距離と正のマス寸法が必要です。");
            }

            Mode = isKatana ? AttackerSlashMode.Katana :
                startDistance <= cellSpacing * 1.5f ? AttackerSlashMode.Dagger : AttackerSlashMode.Whip;
            Reach = Mode == AttackerSlashMode.Dagger ? Mathf.Min(range, cellSpacing * 1.5f) :
                Mode == AttackerSlashMode.Whip ? Mathf.Min(range, startDistance) : range;
            CellSpacing = cellSpacing;
            Lunge = Mathf.Clamp(lunge, 0.0f, Mathf.Min(cellSpacing * 0.5f, Reach));
            _katanaWaveOrigin = Mathf.Min(Mathf.Min(Reach, Lunge + cellSpacing * 0.9f),
                Mathf.Max(0.0f, startDistance - cellSpacing * 0.15f));
            IsMain = isMain;
        }

        /// <summary>
        /// 刃・鞭・前進する斬撃波の中心線を、正規化時刻と形状内の割合で取得します。
        /// </summary>
        public Vector3 GetPoint(float time, float along)
        {
            time = Mathf.Clamp01(time);
            along = Mathf.Clamp01(along);
            if (Mode == AttackerSlashMode.Whip)
            {
                return GetWhipPoint(time, along);
            }
            if (Mode == AttackerSlashMode.Katana)
            {
                return GetKatanaPoint(time, along);
            }

            float direction = IsMain ? 1.0f : -1.0f;
            float swing = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.12f, 0.70f, time));
            float angle = Mathf.Lerp(-70.0f, 70.0f, swing) * Mathf.Deg2Rad;
            angle += Mathf.Sin(along * Mathf.PI) * 0.22f;
            float height = Mathf.Sin(along * Mathf.PI) * CellSpacing * 0.04f;

            float length = (Reach - Lunge) * along;
            Vector3 point = new Vector3(Mathf.Sin(angle) * length * direction, height,
                Lunge + Mathf.Cos(angle) * length);
            return Vector3.ClampMagnitude(point, Reach);
        }

        /// <summary>
        /// 短い刀身の振り抜きから、武器を離れて前方へ走る三日月状の斬撃へ移行します。
        /// </summary>
        /// <remarks>
        /// 刀身は約1.25マス、斬撃波の横幅は最大1.8マスに制限します。
        /// 射程は刀身の拡大ではなく斬撃波の移動で表現します。
        /// </remarks>
        private Vector3 GetKatanaPoint(float time, float along)
        {
            float direction = IsMain ? 1.0f : -1.0f;
            if (time < KatanaWaveStart)
            {
                float swing = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.06f, 0.32f, time));
                float angle = (Mathf.Lerp(-65.0f, 65.0f, swing) + Mathf.Sin(along * Mathf.PI) * 5.0f) * Mathf.Deg2Rad;
                float length = Mathf.Min(Reach - Lunge, CellSpacing * 1.25f) * along;
                Vector3 blade = new Vector3(Mathf.Sin(angle) * length * direction,
                    Mathf.Sin(angle) * along * CellSpacing * 0.08f, Lunge + Mathf.Cos(angle) * length);
                return Vector3.ClampMagnitude(blade, Reach);
            }

            float travel = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(KatanaWaveStart, 0.78f, time));
            float center = Mathf.Lerp(_katanaWaveOrigin, Reach, travel);
            float formation = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(KatanaWaveStart, 0.40f, time));
            float lateral = along * 2.0f - 1.0f;
            float halfWidth = Mathf.Min(CellSpacing * 0.9f, Reach * 0.45f) * formation;
            float depth = Mathf.Min(CellSpacing * 0.28f, Reach * 0.2f) * formation;
            Vector3 wave = new Vector3(lateral * halfWidth * direction,
                lateral * Mathf.Sin(along * Mathf.PI) * CellSpacing * 0.09f * formation,
                center - depth * lateral * lateral);
            return Vector3.ClampMagnitude(wave, Reach);
        }

        /// <summary>
        /// 敵へ向けて先端をまっすぐ伸ばし、控えめなしなりを残して引き戻します。
        /// </summary>
        /// <remarks>
        /// 横薙ぎの角度変化は使用しません。先端は常に対象方向の軸上へ置き、
        /// 根元と先端の間だけを弱くしならせます。
        /// </remarks>
        private Vector3 GetWhipPoint(float time, float along)
        {
            float extension = Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.05f, 0.46f, time)) *
                (1.0f - Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.70f, 0.98f, time)));
            float envelope = Mathf.Sin(along * Mathf.PI);
            float wave = Mathf.Sin((along * 1.15f - time * 1.4f) * Mathf.PI * 2.0f) * envelope;
            float flex = extension * (1.0f - extension * 0.5f);
            float direction = IsMain ? 1.0f : -1.0f;
            Vector3 point = new Vector3(wave * CellSpacing * 0.18f * flex * direction,
                wave * CellSpacing * 0.02f * flex,
                Lunge + (Reach - Lunge) * along * extension);
            return Vector3.ClampMagnitude(point, Reach);
        }

        /// <summary>
        /// 根元と先端を細くした刃または鞭の半幅を取得します。
        /// </summary>
        public float GetHalfWidth(float along)
        {
            float width = Mode == AttackerSlashMode.Whip ? 0.045f :
                Mode == AttackerSlashMode.Katana ? 0.09f : 0.13f;
            float taper = Mathf.Pow(Mathf.Max(0.0f, Mathf.Sin(Mathf.Clamp01(along) * Mathf.PI)), 0.65f);
            return CellSpacing * width * Mathf.Lerp(0.12f, 1.0f, taper);
        }

        /// <summary>
        /// 形成と残像の消失を含む描画上の濃さを取得します。
        /// </summary>
        public static float GetOpacity(float time)
        {
            return Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.0f, 0.14f, time)) *
                (1.0f - Mathf.SmoothStep(0.0f, 1.0f, Mathf.InverseLerp(0.72f, 1.0f, time)));
        }

        /// <summary>
        /// 形成前と消失中の残像へダメージ判定を発生させないようにします。
        /// </summary>
        public static bool CanHit(float time)
        {
            return time >= 0.18f && time <= 0.82f;
        }

        /// <summary>
        /// 実体のある刃・鞭・斬撃波を表示している時間に接触を判定します。
        /// </summary>
        public bool HasActiveContact(float time)
        {
            return CanHit(time) && (Mode != AttackerSlashMode.Katana || time > KatanaWaveStart);
        }

        /// <summary>
        /// 正の有限値を確認します。
        /// </summary>
        private static bool IsPositiveFinite(float value)
        {
            return value > 0.0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
