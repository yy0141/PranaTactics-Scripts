using System;
using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// キャラクターの全身スキンに対応する、一人称用の左右の腕です。
    /// </summary>
    [PreferBinarySerialization]
    public sealed class AttackerArmMeshes : ScriptableObject
    {
        [SerializeField]
        private Mesh _rightArm;

        [SerializeField]
        private Mesh _leftArm;

        /// <summary>
        /// 指定されたキャラクターの使用側の腕を取得します。
        /// </summary>
        public static Mesh Load(string characterName, bool isMain)
        {
            if (string.IsNullOrEmpty(characterName))
            {
                return null;
            }
            if (characterName == "影山 朔")
            {
                return Resources.Load<Mesh>("Model/Presentation/SakuUnbra" + (isMain ? "Right" : "Left"));
            }
            AttackerArmMeshes arms = Resources.Load<AttackerArmMeshes>("Model/Presentation/AttackArms/" + characterName);
            return arms == null ? null : isMain ? arms._rightArm : arms._leftArm;
        }

        /// <summary>
        /// 対応する全身スキンを取得します。
        /// </summary>
        public static SkinnedMeshRenderer FindBody(GameObject model)
        {
            return Array.Find(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), skin =>
                skin.sharedMesh != null && (skin.name == "UnitBody" || skin.name == "ShinoBody"));
        }
    }
}
