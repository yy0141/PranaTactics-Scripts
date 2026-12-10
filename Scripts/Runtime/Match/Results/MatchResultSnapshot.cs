using System;
using System.Collections.Generic;
using System.Linq;

namespace PranaTactics.Match.Results
{
    public enum MatchOutcome
    {
        Victory,
        Defeat,
        Draw
    }

    /// <summary>
    /// シーンの寿命に依存しない、確定した試合結果です。
    /// </summary>
    public sealed class MatchResultSnapshot
    {
        public int LocalPlayerId { get; }
        public int LocalTeamId { get; }
        public MatchOutcome Outcome { get; }
        public IReadOnlyList<TeamResult> Teams { get; }
        public IReadOnlyList<UnitResult> Units { get; }

        /// <summary>
        /// チーム順位と戦績順位を確定し、チームの同率首位を引き分けとして扱います。
        /// </summary>
        public MatchResultSnapshot(int localPlayerId, int localTeamId, IEnumerable<TeamResult> teams, IEnumerable<UnitResult> units)
        {
            LocalPlayerId = localPlayerId;
            LocalTeamId = localTeamId;
            List<TeamResult> orderedTeams = teams.OrderBy(team => team.Rank).ThenBy(team => team.TeamId).ToList();
            Teams = orderedTeams.AsReadOnly();
            Units = units.OrderByDescending(unit => unit.Kills)
                .ThenByDescending(unit => unit.DamageDealt)
                .ThenBy(unit => unit.DamageReceived)
                .ThenBy(unit => unit.TeamId).ThenBy(unit => unit.PlayerId).ToList().AsReadOnly();
            TeamResult localTeam = orderedTeams.Find(team => team.TeamId == localTeamId);
            Outcome = localTeam == null || localTeam.Rank > 1
                ? MatchOutcome.Defeat
                : orderedTeams.Count(team => team.Rank == 1) > 1 ? MatchOutcome.Draw : MatchOutcome.Victory;
        }
    }

    /// <summary>
    /// 得点の内訳と生存人数を保持します。
    /// </summary>
    public sealed class TeamResult
    {
        public int TeamId { get; }
        public int Rank { get; }
        public int DefeatScore { get; }
        public int SurvivalBonus { get; }
        public int Total => DefeatScore + SurvivalBonus;
        public int Survivors { get; }

        /// <summary>
        /// 試合ルールが確定した順位と得点内訳を保存します。
        /// </summary>
        public TeamResult(int teamId, int rank, int defeatScore, int survivalBonus, int survivors)
        {
            TeamId = teamId;
            Rank = rank;
            DefeatScore = defeatScore;
            SurvivalBonus = survivalBonus;
            Survivors = survivors;
        }
    }

    /// <summary>
    /// 一体のUnitの最終戦績を保持します。
    /// </summary>
    public sealed class UnitResult
    {
        public int PlayerId { get; }
        public int TeamId { get; }
        public string Name { get; }
        public string Role { get; }
        public int Kills { get; }
        public float DamageDealt { get; }
        public float DamageReceived { get; }
        public bool IsAlive { get; }
        public bool HasPlayerBreakdown { get; }
        public int PlayerKills { get; }
        public float PlayerDamageDealt { get; }
        public float PlayerDamageReceived { get; }

        /// <summary>
        /// ランキングの比較対象となる戦績がすべて一致するか確認します。
        /// </summary>
        public bool HasSameRankingScore(UnitResult other)
        {
            return other != null && Kills == other.Kills &&
                DamageDealt == other.DamageDealt && DamageReceived == other.DamageReceived;
        }

        /// <summary>
        /// シーン内オブジェクトを参照せずに表示値を保存します。
        /// </summary>
        /// <param name="kills">
        /// 全攻撃者の中で最大貢献者になった敵の数です。
        /// </param>
        public UnitResult(int playerId, int teamId, string name, string role, int kills, float damageDealt, float damageReceived,
            bool isAlive, bool hasPlayerBreakdown = false, int playerKills = 0,
            float playerDamageDealt = 0.0f, float playerDamageReceived = 0.0f)
        {
            PlayerId = playerId;
            TeamId = teamId;
            Name = name ?? string.Empty;
            Role = role ?? string.Empty;
            Kills = kills;
            DamageDealt = damageDealt;
            DamageReceived = damageReceived;
            IsAlive = isAlive;
            HasPlayerBreakdown = hasPlayerBreakdown;
            PlayerKills = playerKills;
            PlayerDamageDealt = playerDamageDealt;
            PlayerDamageReceived = playerDamageReceived;
        }
    }

    /// <summary>
    /// 被攻撃側の所有者が同期する累積戦績DTOです。
    /// </summary>
    [Serializable]
    public sealed class UnitBattleRecord
    {
        public int PlayerId;
        public int TeamId;
        public string Name;
        public string Role;
        /// <summary>
        /// 撃破後もキャラクター画像と装備構成を参照するためのUnit名です。
        /// </summary>
        public string CharacterName;
        public bool IsAlive = true;
        public int Revision;
        public string RoundId;
        public int DefeatedBy = -1;
        /// <summary>
        /// 致死攻撃の兵装がメインかどうかです。
        /// </summary>
        public bool FatalPranamIsMain;
        /// <summary>
        /// 致死攻撃を生成した兵装スロットです。
        /// </summary>
        public int FatalPranamSlot = -1;
        /// <summary>
        /// 撃破ポイントの獲得チームが確定しているかどうかです。
        /// </summary>
        public bool HasDefeatCredit;
        /// <summary>
        /// 最大貢献ユニットの所属チームです。
        /// </summary>
        public int ScoringTeamId = -1;
        /// <summary>
        /// 全攻撃者の中で最大の撃破貢献を行ったユニットです。
        /// </summary>
        public int CreditedPlayerId = -1;
        /// <summary>
        /// 現在プレイヤーが操作しているかどうかです。
        /// </summary>
        public bool IsPlayerControlled;
        /// <summary>
        /// 試合中にプレイヤーへ操作権限が渡ったことがあるかどうかです。
        /// </summary>
        public bool HasPlayerControl;
        /// <summary>
        /// 試合中にAIが操作したことがあるかどうかです。
        /// </summary>
        public bool HasAIControl;
        /// <summary>
        /// プレイヤー操作中に受けた実ダメージです。
        /// </summary>
        public float PlayerDamageReceived;
        /// <summary>
        /// 致死攻撃を生成した操作側がプレイヤーかどうかです。
        /// </summary>
        public bool FatalAttackWasPlayerControlled;
        /// <summary>
        /// 最大貢献Unit内の操作側別比較でプレイヤー側が撃破を獲得したかどうかです。
        /// </summary>
        public bool CreditedToPlayerControl;
        public List<DamageSourceRecord> Sources = new();
    }

    /// <summary>
    /// 攻撃者ごとの実際のHP減少量を同期します。
    /// </summary>
    [Serializable]
    public sealed class DamageSourceRecord
    {
        public int PlayerId;
        public float Damage;
        /// <summary>
        /// プレイヤーが発射・設置した攻撃による実ダメージです。
        /// </summary>
        public float PlayerDamage;
        /// <summary>
        /// この攻撃元の最後の有効ダメージを生成した操作側です。
        /// </summary>
        public bool LastAttackWasPlayerControlled;
    }
}
