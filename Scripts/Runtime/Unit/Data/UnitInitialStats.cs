using System;

namespace PranaTactics.Unit
{
    /// <summary>
    /// 通信とUnityシリアライズで共有する、Unit生成時のステータス上書きDTOです。
    /// </summary>
    /// <remarks>
    /// NullableはJsonUtilityで保存できないため、指定有無と値を別々に保持します。
    /// </remarks>
    [Serializable]
    public sealed class UnitInitialStats
    {
        /// <summary>
        /// 移動速度を上書きするかどうかです。
        /// </summary>
        public bool HasMoveSpeed;

        /// <summary>
        /// 指定された移動速度です。
        /// </summary>
        public float MoveSpeed;

        /// <summary>
        /// 最大・初期プラーナ量を上書きするかどうかです。
        /// </summary>
        public bool HasPranaCapacity;

        /// <summary>
        /// 指定された最大・初期プラーナ量です。
        /// </summary>
        public float PranaCapacity;

        /// <summary>
        /// 各Macro Phaseの行動力を上書きするかどうかです。
        /// </summary>
        public bool HasActionPoint;

        /// <summary>
        /// 指定された行動力です。
        /// </summary>
        public int ActionPoint;

        /// <summary>
        /// ソロAI用のHPと兵装の攻撃力・防御力の倍率を適用するかどうかです。
        /// </summary>
        public bool HasAiCombatMultipliers;

        public float AiHealthMultiplier;
        /// <summary>
        /// 兵装の攻撃力と防御力に共通の倍率です。生成情報の互換性のため既存のフィールド名を使用します。
        /// </summary>
        public float AiAttackMultiplier;

        /// <summary>
        /// 生成情報の指定値が有効かどうかを確認します。
        /// </summary>
        public bool IsValid()
        {
            return (!HasMoveSpeed || (MoveSpeed >= 0.0f && !float.IsNaN(MoveSpeed) && !float.IsInfinity(MoveSpeed))) &&
                (!HasPranaCapacity || (PranaCapacity > 0.0f && !float.IsNaN(PranaCapacity) && !float.IsInfinity(PranaCapacity))) &&
                (!HasActionPoint || ActionPoint >= 0) &&
                (!HasAiCombatMultipliers ||
                    (AiHealthMultiplier > 0.0f && IsFiniteNonNegative(AiHealthMultiplier) &&
                    IsFiniteNonNegative(AiAttackMultiplier)));
        }

        /// <summary>
        /// 0以上の有限値か確認します。
        /// </summary>
        private static bool IsFiniteNonNegative(float value)
        {
            return value >= 0.0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
