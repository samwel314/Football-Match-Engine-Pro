namespace FootballMatchEngine;

public sealed class MatchSimulator
{
    private readonly SimulationParameters _parameters;

    public MatchSimulator(SimulationParameters? parameters = null) => _parameters = parameters ?? new SimulationParameters();

    public MatchOutput Simulate(MatchInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);

        var random = new SeededRandom(input.Seed);
        var homePossession = 0;
        var homeGoals = 0;
        var awayGoals = 0;
        var events = new List<MatchEvent>();

        // Team strength is what decides control of the ball and chance quality.
        var homeRating = TeamAverage(input.Home, s => s.Rating, _parameters.LeagueRating);
        var awayRating = TeamAverage(input.Away, s => s.Rating, _parameters.LeagueRating);
        var homePassing = TeamAverage(input.Home, s => s.AccuratePassesPct, _parameters.LeaguePassAccuracy);
        var awayPassing = TeamAverage(input.Away, s => s.AccuratePassesPct, _parameters.LeaguePassAccuracy);
        var control = (homeRating - awayRating) * _parameters.PossessionPerRatingPoint
            + (homePassing - awayPassing) * _parameters.PossessionPerPassPoint
            + _parameters.HomeAdvantage;
        var baseHomeShare = 1 / (1 + Math.Exp(-control)); // equal teams => 0.5

        for (var minute = 1; minute <= _parameters.MatchMinutes; minute++)
        {
            var homeShare = Math.Clamp(baseHomeShare + NextCentered(random) * _parameters.PossessionNoisePerMinute, 0.05, 0.95);
            var homeHasBall = random.NextDouble() < homeShare;
            if (homeHasBall) homePossession++;

            var attacking = homeHasBall ? input.Home : input.Away;
            var defending = homeHasBall ? input.Away : input.Home;
            var quality = TeamScoringQuality(attacking);
            var keeperQuality = GoalkeeperQuality(defending);
            var ratingGap = homeHasBall ? homeRating - awayRating : awayRating - homeRating;
            var probability = Math.Clamp(_parameters.GoalProbabilityPerPossessionMinute * Math.Exp(ratingGap * _parameters.ChanceImpactPerRatingPoint) * quality / keeperQuality,
                _parameters.MinimumGoalProbability, _parameters.MaximumGoalProbability);

            if (random.NextDouble() < probability)
            {
                var scorer = SelectScorer(attacking, random);
                if (homeHasBall) homeGoals++; else awayGoals++;
                events.Add(new MatchEvent(minute, homeHasBall ? TeamSide.Home : TeamSide.Away, MatchEventType.Goal, scorer.Id));
            }
        }

        var homePercent = (int)Math.Round(100.0 * homePossession / _parameters.MatchMinutes, MidpointRounding.AwayFromZero);
        homePercent = Math.Clamp(homePercent, 0, 100);
        var result = homeGoals > awayGoals ? MatchResultKind.HomeWin : homeGoals < awayGoals ? MatchResultKind.AwayWin : MatchResultKind.Draw;
        return new MatchOutput(_parameters.EngineVersion, result, new MatchScore(homeGoals, awayGoals), new Possession(homePercent, 100 - homePercent), events);
    }

    private double TeamAverage(TeamInput team, Func<PlayerStats, double?> select, double prior) =>
        team.Players.Average(p =>
        {
            var value = p.Stats is null ? null : select(p.Stats);
            if (value is not { } x || !double.IsFinite(x)) return prior;
            var minutes = PositiveOrZero(p.Stats!.Minutes);
            var confidence = minutes / (minutes + _parameters.ScoringRatePriorMinutes);
            return confidence * x + (1 - confidence) * prior;
        });

    private double TeamScoringQuality(TeamInput team)
    {
        var outfield = team.Players.Where(p => !IsGoalkeeper(p.Position)).ToArray();
        var qualities = outfield.Select(PlayerScoringQuality).OrderDescending().Take(5).ToArray();
        return qualities.Length == 0 ? 1 : Math.Clamp(qualities.Average(), 0.75, 1.25);
    }

    private double PlayerScoringQuality(PlayerInput player)
    {
        var stats = player.Stats;
        if (stats is null) return 1;
        var minutes = PositiveOrZero(stats.Minutes);
        var goalsPer90 = Per90(stats.Goals, minutes, _parameters.LeagueGoalsPer90);
        var shotsPer90 = Per90(stats.ShotsTotal, minutes, _parameters.LeagueShotsPer90);
        var prior = _parameters.ScoringRatePriorMinutes;
        var shrunkGoals = (goalsPer90 * minutes + _parameters.LeagueGoalsPer90 * prior) / (minutes + prior);
        var shrunkShots = (shotsPer90 * minutes + _parameters.LeagueShotsPer90 * prior) / (minutes + prior);
        var scoringSignal = Math.Clamp(shrunkGoals / Math.Max(_parameters.LeagueGoalsPer90, 0.01), 0.5, 1.5) * 0.65
            + Math.Clamp(shrunkShots / Math.Max(_parameters.LeagueShotsPer90, 0.01), 0.5, 1.5) * 0.35;
        var ratingSignal = stats.Rating is { } rating ? Math.Clamp(1 + (rating - 6.8) * _parameters.RatingImpactPerPoint, 0.8, 1.2) : 1;
        return Math.Clamp(1 + (scoringSignal * ratingSignal - 1) * _parameters.MaximumPlayerQualityImpact, 0.75, 1.25);
    }

    private double GoalkeeperQuality(TeamInput team)
    {
        var keeper = team.Players.Single(p => IsGoalkeeper(p.Position));
        var stats = keeper.Stats;
        if (stats is null) return 1;
        var minutes = PositiveOrZero(stats.Minutes);
        var savesPer90 = Per90(stats.Saves, minutes, 2.8);
        var shrunk = (savesPer90 * minutes + 2.8 * _parameters.ScoringRatePriorMinutes) / (minutes + _parameters.ScoringRatePriorMinutes);
        return Math.Clamp(1 + (shrunk - 2.8) * 0.025, 0.85, 1.15);
    }

    private PlayerInput SelectScorer(TeamInput team, SeededRandom random)
    {
        var players = team.Players.Where(p => !IsGoalkeeper(p.Position)).ToArray();
        var weights = players.Select(p => PositionScoringWeight(p.Position) * PlayerScoringQuality(p)).ToArray();
        var sum = weights.Sum();
        var value = random.NextDouble() * sum;
        for (var i = 0; i < players.Length; i++)
        {
            value -= weights[i];
            if (value <= 0) return players[i];
        }
        return players[^1];
    }

    private static double PositionScoringWeight(string position) => position.ToUpperInvariant() switch
    {
        "ST" or "CF" => 3.0,
        "LW" or "RW" => 1.8,
        "CAM" or "AM" => 1.4,
        "LM" or "RM" => 1.0,
        "CM" => 0.7,
        "CDM" or "DM" => 0.4,
        "LB" or "RB" or "LWB" or "RWB" => 0.35,
        "CB" => 0.3,
        _ => .3
    };

    private static void Validate(MatchInput input)
    {
        ValidateTeam(input.Home, nameof(input.Home));
        ValidateTeam(input.Away, nameof(input.Away));
        var ids = input.Home.Players.Select(p => p.Id).Concat(input.Home.Bench.Select(p => p.Id))
            .Concat(input.Away.Players.Select(p => p.Id)).Concat(input.Away.Bench.Select(p => p.Id)).ToArray();
        if (ids.Distinct().Count() != ids.Length) throw new ArgumentException("Player IDs must be unique across both teams and benches.", nameof(input));
    }

    private static void ValidateTeam(TeamInput team, string name)
    {
        if (team is null) throw new ArgumentException($"{name} is required.");
        if (team.Players is null || team.Players.Count != 11) throw new ArgumentException($"{name} must have exactly 11 starting players.");
        if (team.Players.Count(p => IsGoalkeeper(p.Position)) != 1) throw new ArgumentException($"{name} must have exactly one starting goalkeeper.");
        if (team.Bench is null) throw new ArgumentException($"{name}.Bench is required.");
    }

    private static bool IsGoalkeeper(string position) => string.Equals(position, "GK", StringComparison.OrdinalIgnoreCase);
    private static double PositiveOrZero(double? value) => value is { } x && double.IsFinite(x) && x > 0 ? x : 0;
    private static double Per90(double? count, double minutes, double fallback) => count is { } value && double.IsFinite(value) && value >= 0 && minutes > 0 ? value * 90 / minutes : fallback;
    private static double NextCentered(SeededRandom random) => (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5) * 2;
}
