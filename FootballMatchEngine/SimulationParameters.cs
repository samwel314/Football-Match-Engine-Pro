namespace FootballMatchEngine;

/// <summary>All tunable simulation values live here.</summary>
public sealed record SimulationParameters
{
    public string EngineVersion { get; init; } = "1.2.1";
    public int MatchMinutes { get; init; } = 90;
    public double HomeAdvantage { get; init; } = 0;
    public double LeagueRating { get; init; } = 6.8;
    public double LeaguePassAccuracy { get; init; } = 78;
    public double PossessionPerRatingPoint { get; init; } = 0.45;
    public double PossessionPerPassPoint { get; init; } = 0.025;
    public double ChanceImpactPerRatingPoint { get; init; } = 0.60;
    public double PossessionNoisePerMinute { get; init; } = 0.16;
    public double GoalProbabilityPerPossessionMinute { get; init; } = 0.029;
    public double MinimumGoalProbability { get; init; } = 0.003;
    public double MaximumGoalProbability { get; init; } = 0.12;
    public double ScoringRatePriorMinutes { get; init; } = 900;
    public double LeagueGoalsPer90 { get; init; } = 0.45;
    public double LeagueShotsPer90 { get; init; } = 2.8;
    public double RatingImpactPerPoint { get; init; } = 0.10;
    public double MaximumPlayerQualityImpact { get; init; } = 0.22;
    public double PossessionPerPlayerAdvantage { get; init; } = 0.22;
    public double FoulProbabilityPerMinute { get; init; } = 0.26;
    public double FoulRateImpact { get; init; } = 0.12;
    public double LeagueFoulsPer90 { get; init; } = 0.55;
    public double LeagueTacklesPer90 { get; init; } = 1.5;
    public double YellowCardProbabilityPerFoul { get; init; } = 0.17;
    public double RepeatYellowCardProbabilityPerFoul { get; init; } = 0.025;
    public double DirectRedProbabilityPerFoul { get; init; } = 0.001;
    public double PenaltyProbabilityPerFoul { get; init; } = 0.012;
    public double PenaltyConversionProbability { get; init; } = 0.76;
    public double EmergencyGoalkeeperFactor { get; init; } = 0.35;
    public double LeagueSavesPer90 { get; init; } = 2.8;
    public double GoalkeeperSaveImpactPerSave { get; init; } = 0.025;
    public double TacklesReduceFoulRateFactor { get; init; } = 0.15;
    public double DefaultYellowCardProbability { get; init; } = 0.17;
    public double SecondYellowCardProbability { get; init; } = 0.025;
    public double PenaltyMinimumScoringQuality { get; init; } = 0.75;
}
