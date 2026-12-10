using System;

namespace PranaTactics.AI.Solo
{
    public enum AiTrapKind
    {
        Damage,
        Reveal,
        Restraint
    }

    public enum AiTrapRole
    {
        Specialist,
        Secondary,
        SniperGuard,
        TeamSupport
    }

    /// <summary>
    /// 経路への先回り、設置役、味方の追撃と高台防衛から罠の設置価値を計算します。
    /// </summary>
    internal static class AiTrapTacticalPolicy
    {
        /// <summary>
        /// キャラ名に依存せず、主兵装と装備数から設置時の役割を決めます。
        /// </summary>
        internal static AiTrapRole ResolveRole(
            int attackCount, int trapCount, bool hasMainTrap, bool isSniper, bool isSupporter = false)
        {
            if (isSniper && attackCount > 0)
            {
                return AiTrapRole.SniperGuard;
            }

            if (isSupporter && trapCount > 0 && (hasMainTrap || trapCount >= attackCount))
            {
                return AiTrapRole.TeamSupport;
            }

            return attackCount == 0 || (hasMainTrap && trapCount >= attackCount) ||
                (trapCount >= 2 && trapCount >= attackCount) ? AiTrapRole.Specialist : AiTrapRole.Secondary;
        }

        /// <summary>
        /// 設置が間に合わない地点や重複配置を除外し、戦闘機会と設置コストを比較します。
        /// </summary>
        internal static float Evaluate(AiTrapKind kind, AiTrapRole role, float probability,
            float travelSeconds, float enemyArrivalSeconds, int travelSteps, int coveringAllies,
            bool guardsHighGround, bool isChokepoint, bool observedStealth, bool overlapsAlliedTrap,
            float pranaRatioAfterPlacement, float recoverySeconds, bool hasImmediateAttack)
        {
            if (probability <= 0.05f || overlapsAlliedTrap ||
                pranaRatioAfterPlacement < 0.15f || travelSeconds + 0.25f >= enemyArrivalSeconds)
            {
                return float.NegativeInfinity;
            }

            float utility = Math.Min(1.0f, probability) * 45.0f +
                Math.Min(2, coveringAllies) * 10.0f + (isChokepoint ? 12.0f : 0.0f) -
                travelSteps * (role == AiTrapRole.Specialist || role == AiTrapRole.TeamSupport ? 2.5f : 5.0f) - recoverySeconds * 2.0f;
            utility += role == AiTrapRole.Specialist ? 18.0f : 0.0f;
            utility += role == AiTrapRole.TeamSupport ? 14.0f : 0.0f;
            utility += role == AiTrapRole.TeamSupport && coveringAllies > 0 && kind != AiTrapKind.Damage ? 12.0f : 0.0f;
            utility += guardsHighGround ? (role == AiTrapRole.SniperGuard ? 28.0f : 12.0f) : 0.0f;
            utility += kind == AiTrapKind.Reveal ? (observedStealth ? 24.0f : -15.0f) : 0.0f;
            utility += kind == AiTrapKind.Restraint && coveringAllies > 0 ? 18.0f : 0.0f;
            utility -= hasImmediateAttack && role != AiTrapRole.Specialist
                ? role == AiTrapRole.TeamSupport ? 12.0f : 24.0f : 0.0f;
            return utility;
        }

        /// <summary>
        /// 観測した拘束・暴露から、追撃可能な対象の優先度を返します。
        /// </summary>
        internal static float EvaluateFollowUp(bool restrained, bool revealed)
        {
            return (restrained ? 22.0f : 0.0f) + (revealed ? 10.0f : 0.0f);
        }
    }
}
