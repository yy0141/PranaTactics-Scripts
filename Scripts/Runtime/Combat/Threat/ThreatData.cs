using System;
using UnityEngine;

namespace PranaTactics.Combat
{
    [Serializable]
    public struct ThreatData
    {
        /// <summary>
        /// 攻撃の破棄と非表示を戦闘補助が確認するための実体です。
        /// </summary>
        public GameObject Projectile;

        /// <summary>
        /// 攻撃を行ったプレイヤーの識別子です。
        /// </summary>
        public int AttackerPlayerId;

        /// <summary>
        /// 脅威情報を識別するための識別子です。
        /// </summary>
        public int ThreatId;

        /// <summary>
        /// メイン兵装による攻撃かどうかを示します。
        /// </summary>
        public bool IsMainWeapon;

        /// <summary>
        /// 脅威が検出された位置です。
        /// </summary>
        public Vector3 Position;

        /// <summary>
        /// 攻撃が進行する方向です。
        /// </summary>
        public Vector3 Direction;

        /// <summary>
        /// 攻撃によって与えられるダメージ量です。
        /// </summary>
        public float Damage;

        /// <summary>
        /// 攻撃オブジェクトの移動速度です。
        /// </summary>
        public float Speed;

        /// <summary>
        /// 攻撃が対象を追尾する誘導攻撃かどうかを示します。
        /// </summary>
        public bool IsHoming;

        /// <summary>
        /// 攻撃方向が対象に合わせて継続的に更新されるかどうかを示します。
        /// </summary>
        public bool IsTracking;

        /// <summary>
        /// 落下軌道を持つ弾です。破棄後は命中予測から除外します。
        /// </summary>
        public GameObject OverheadProjectile;

        /// <summary>
        /// 通知時点から落下開始位置に到達するまでの秒数です。
        /// </summary>
        public float DescentDelay;

        public bool IsOverhead => OverheadProjectile is not null;

        /// <summary>
        /// 脅威情報に関連付けられた時刻です。
        /// </summary>
        public float Timestamp;
    }
}
