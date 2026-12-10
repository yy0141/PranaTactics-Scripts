using UnityEngine;

using PranaTactics.Prana;
using PranaTactics.Pranam;

namespace PranaTactics.Validation
{
    /// <summary>
    /// 専用シーンで対象の旋回を続けながら、重力フィールドの形成、維持、解除を再生します。
    /// </summary>
    public sealed class GravityRestraintVfxPreview : MonoBehaviour
    {
        [SerializeField]
        private GravityRestraintTrapperPranamData _trapData;
        [SerializeField]
        private Transform[] _targets;
        private GravityRestraintVfxController[] _effects;
        private float _startedAt = -10.0f;

        /// <summary>
        /// 表示参照の領域を一度だけ確保します。
        /// </summary>
        private void Awake()
        {
            _effects = new GravityRestraintVfxController[_targets.Length];
        }

        /// <summary>
        /// 4秒間の表示を6秒周期で再生します。ゲームプレイの拘束は適用しません。
        /// </summary>
        private void Update()
        {
            if (_trapData == null || _trapData.EffectProfile == null)
            {
                return;
            }
            GravityRestraintEffectProfile profile = _trapData.EffectProfile;
            if (Time.time - _startedAt >= 6.0f)
            {
                _startedAt = Time.time;
                GravityRestraintEffectManager manager = GravityRestraintEffectManager.GetOrCreate(gameObject.scene);
                for (int i = 0; i < _targets.Length; i++)
                {
                    _effects[i] = manager.PlayBind(profile, _trapData.EffectRadius);
                    _effects[i].SetPose(_targets[i].position + Vector3.up * profile.GroundOffset, Vector3.up);
                }
            }
            for (int i = 0; i < _targets.Length; i++)
            {
                _targets[i].rotation = Quaternion.Euler(0, Time.time * 35.0f, 0);
                if (Time.time - _startedAt >= 4.0f && _effects[i] != null && _effects[i].gameObject.activeSelf)
                {
                    _effects[i].PlayRelease();
                }
            }
        }
    }
}
