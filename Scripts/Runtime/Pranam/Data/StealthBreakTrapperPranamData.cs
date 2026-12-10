using UnityEngine;

using PranaTactics.Prana;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// ステルス妨害罠の効果半径、無効化時間と演出を設定します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Pranam/Stealth Break Trapper Data")]
    public sealed class StealthBreakTrapperPranamData : TrapperPranamData
    {
        /// <summary>
        /// 効果判定とパルスリングの最大半径に共通で使用するワールド単位の距離です。
        /// </summary>
        [Tooltip("効果判定とVFXの最大半径がこの値に自動連動します。ワールド単位です。")]
        [SerializeField, Min(0.01f)]
        private float _effectRadius = 8.0f;
        [SerializeField, Min(0.01f)]
        private float _debuffDuration = 4.0f;
        [SerializeField]
        private StealthBreakEffectProfile _effectProfile;

        public float EffectRadius => Mathf.Max(0.01f, _effectRadius);
        public float DebuffDuration => Mathf.Max(0.01f, _debuffDuration);
        public StealthBreakEffectProfile EffectProfile => _effectProfile;
    }
}
