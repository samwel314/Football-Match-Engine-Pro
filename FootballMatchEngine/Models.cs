namespace FootballMatchEngine;

public enum TeamSide { Home, Away }
public enum MatchResultKind { HomeWin, Draw, AwayWin }
public enum MatchEventType { Goal, PenaltyGoal, PenaltyMissed, Foul, YellowCard, RedCard, Substitution, ShotSaved, ShotMissed, Corner, Tackle, Interception, Injury }
public enum Mentality { Defensive, Balanced, Attacking }
public enum Pressing { Low, Medium, High }
public enum PassingStyle { Short, Mixed, Long }

public sealed record PlayerStats
{
    public double? Minutes { get; init; }
    public double? Rating { get; init; }
    /// <summary>Base strength 0-100. Used instead of Rating when set.</summary>
    public double? Ability { get; init; }
    public double? Goals { get; init; }
    public double? ShotsTotal { get; init; }
    public double? Tackles { get; init; }
    public double? Fouls { get; init; }
    public double? Saves { get; init; }
    public double? AccuratePassesPct { get; init; }
}

public sealed record PlayerInput(int Id, string Position, string NaturalPosition, PlayerStats? Stats = null);
public sealed record BenchPlayerInput(int Id, string NaturalPosition, PlayerStats? Stats = null);
public sealed record SubstitutionInput(int Minute, int OutId, int InId);
public sealed record TacticsInput(Mentality Mentality, Pressing Pressing, PassingStyle Passing);
public sealed record TeamInput(
    string Formation,
    TacticsInput Tactics,
    IReadOnlyList<PlayerInput> Players,
    IReadOnlyList<BenchPlayerInput> Bench,
    IReadOnlyList<SubstitutionInput> Substitutions);
public sealed record MatchInput(long Seed, TeamInput Home, TeamInput Away, bool Knockout = false);
public sealed record PlayerReport(int PlayerId, TeamSide Team, double Ability, double Form, int MinutesPlayed, double? MatchRating);
public sealed record ShootoutScore(int Home, int Away);

public sealed record MatchEvent(int Minute, TeamSide Team, MatchEventType Type, int? PlayerId = null, int? AssistId = null, int? OutId = null, int? InId = null);
public sealed record MatchScore(int Home, int Away);
public sealed record Possession(int Home, int Away);
/// <summary>Line strength at kick-off, on the same scale as player rating.</summary>
public sealed record TeamStrength(double Attack, double Midfield, double Defence);
public sealed record SkippedSubstitution(int Minute, TeamSide Team, int OutId, int InId, string Reason);
public sealed record MatchOutput(string EngineVersion, MatchResultKind Result, MatchScore Score, Possession Possession, IReadOnlyList<MatchEvent> Events)
{
    public IReadOnlyList<PlayerReport> Players { get; init; } = [];
    public string HomeShape { get; init; } = "";
    public string AwayShape { get; init; } = "";
    public int AddedMinutes { get; init; }
    public ShootoutScore? Shootout { get; init; }
    public TeamStrength? HomeStrength { get; init; }
    public TeamStrength? AwayStrength { get; init; }

    /// <summary>Requested substitutions that could not happen during the match.</summary>
    public IReadOnlyList<SkippedSubstitution> SkippedSubstitutions { get; init; } = [];
}
