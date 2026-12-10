using UnityEngine;

using PranaTactics.Prana;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 円形範囲内の敵全員の移動を一定時間停止する罠の設定です。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Pranam/Gravity Restraint Trap")]
    public sealed class GravityRestraintTrapperPranamData : TrapperPranamData
    {
        /// <summary>
        /// 効果判定とVFXの共通半径をワールド単位で指定します。
        /// </summary>
        [SerializeField, Min(0.1f)]
        [Tooltip("発動時の効果判定とVFXの最大半径がこの値に連動します。")]
        private float _effectRadius = 1.2f;
        [SerializeField, Min(0.01f)]
        private float _restraintDuration = 4.0f;
        [SerializeField]
        private GravityRestraintEffectProfile _effectProfile;

        public float RestraintDuration => Mathf.Max(0.01f, _restraintDuration);
        public float EffectRadius => Mathf.Max(0.1f, _effectRadius);
        public GravityRestraintEffectProfile EffectProfile => _effectProfile;
    }
}
