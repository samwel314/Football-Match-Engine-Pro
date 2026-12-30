namespace FootballMatchEngine;

/// <summary>All tunable simulation values live here.</summary>
public sealed record SimulationParameters
{
    public string EngineVersion { get; init; } = "2.0.0";
    public int MatchMinutes { get; init; } = 90;
    public int MaxSubstitutions { get; init; } = 5;
    public double HomeAdvantage { get; init; } = 0;

    public double LeagueRating { get; init; } = 6.8;
    public double LeaguePassAccuracy { get; init; } = 77;
    public double LeagueGoalsPer90 { get; init; } = 0.12;
    public double LeagueShotsPer90 { get; init; } = 1.22;
    public double LeagueFoulsPer90 { get; init; } = 1.19;
    public double LeagueTacklesPer90 { get; init; } = 1.94;
    public double LeagueSavesPer90 { get; init; } = 2.84;
    public double ScoringRatePriorMinutes { get; init; } = 900;

    public double PossessionPerRatingPoint { get; init; } = 0.45;
    public double PossessionPerPassPoint { get; init; } = 0.025;
    public double PossessionPerPlayerAdvantage { get; init; } = 0.22;
    public double PossessionNoisePerMinute { get; init; } = 0.16;

    public double GoalProbabilityPerPossessionMinute { get; init; } = 0.0272;
    public double MinimumGoalProbability { get; init; } = 0.003;
    public double MaximumGoalProbability { get; init; } = 0.12;
    public double ChanceImpactPerRatingPoint { get; init; } = 0.60;
    public double RatingImpactPerPoint { get; init; } = 0.10;
    public double MaximumPlayerQualityImpact { get; init; } = 0.22;
    public double GoalkeeperSaveImpactPerSave { get; init; } = 0.025;
    public double EmergencyGoalkeeperFactor { get; init; } = 0.35;

    // Fatigue and positions, in rating points
    public double FatigueRatingDropPer90 { get; init; } = 1.2;
    public double SameGroupPositionPenalty { get; init; } = 0.25;
    public double OtherGroupPositionPenalty { get; init; } = 0.9;

    public double FoulProbabilityPerMinute { get; init; } = 0.265;
    public double FoulRateImpact { get; init; } = 0.12;
    public double TacklesReduceFoulRateFactor { get; init; } = 0.15;
    public double DefaultYellowCardProbability { get; init; } = 0.163;
    public double SecondYellowCardProbability { get; init; } = 0.025;
    public double DirectRedProbabilityPerFoul { get; init; } = 0.0045;
    public double PenaltyProbabilityPerFoul { get; init; } = 0.0097;
    public double PenaltyConversionProbability { get; init; } = 0.76;

    // Story events: they never change the score
    public double ShotSavedPerPossessionMinute { get; init; } = 0.066;
    public double ShotMissedPerPossessionMinute { get; init; } = 0.196;
    public double CornerAfterSaveProbability { get; init; } = 0.6;
    public double CornerAfterMissProbability { get; init; } = 0.4;
    public double AssistProbability { get; init; } = 0.75;

    public double RatingSpread { get; init; } = 1.0;
    public double FormRange { get; init; } = 0.25;
    public int MinimumRatedMinutes { get; init; } = 10;
    public int MinAddedMinutes { get; init; } = 2;
    public int MaxAddedMinutes { get; init; } = 6;
    public int LatePhaseMinute { get; init; } = 70;
    public double ChasingChanceMultiplier { get; init; } = 1.15;
    public double CounterChanceMultiplier { get; init; } = 1.10;
    public double TacklePerMinute { get; init; } = 0.42;
    public double InterceptionPerMinute { get; init; } = 0.35;
    public double InjuryPerTeamMinute { get; init; } = 0.0015;

    // Tactics (Balanced / Medium / Mixed are neutral)
    public double AttackingChanceMultiplier { get; init; } = 1.18;
    public double DefensiveChanceMultiplier { get; init; } = 0.84;
    public double PressingControlBonus { get; init; } = 0.20;
    public double HighPressingFatigueMultiplier { get; init; } = 1.20;
    public double LowPressingFatigueMultiplier { get; init; } = 0.82;
    public double HighPressingFoulMultiplier { get; init; } = 1.20;
    public double LowPressingFoulMultiplier { get; init; } = 0.85;
    public double ShortPassingControlBonus { get; init; } = 0.12;
    public double ShortPassingControlPerPassPoint { get; init; } = 0.02;
    public double ShortPassingRiskPerPassPoint { get; init; } = 0.02;
    public double LongPassingControlPenalty { get; init; } = 0.18;
    public double LongPassingChanceMultiplier { get; init; } = 1.08;
    public double LongBallAgainstHighPressMultiplier { get; init; } = 1.30;
    public double HighPressAgainstShortBonus { get; init; } = 0.12;
    public double ShortAgainstLowPressChanceMultiplier { get; init; } = 1.10;

    // How much having more (or fewer) players in a line matters, in rating points
    public double FormationImpact { get; init; } = 1.2;
}
