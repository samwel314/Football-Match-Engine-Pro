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
        var home = new TeamState(input.Home);
        var away = new TeamState(input.Away);
        var homePossession = 0;
        var homeGoals = 0;
        var awayGoals = 0;
        var events = new List<MatchEvent>();

        var homeRating = TeamAverage(input.Home, s => s.Rating, _parameters.LeagueRating);
        var awayRating = TeamAverage(input.Away, s => s.Rating, _parameters.LeagueRating);
        var homePassing = TeamAverage(input.Home, s => s.AccuratePassesPct, _parameters.LeaguePassAccuracy);
        var awayPassing = TeamAverage(input.Away, s => s.AccuratePassesPct, _parameters.LeaguePassAccuracy);

        for (var minute = 1; minute <= _parameters.MatchMinutes; minute++)
        {
            var control = (homeRating - awayRating) * _parameters.PossessionPerRatingPoint
                + (homePassing - awayPassing) * _parameters.PossessionPerPassPoint
                + (home.Active.Count - away.Active.Count) * _parameters.PossessionPerPlayerAdvantage
                + _parameters.HomeAdvantage;
            var baseHomeShare = 1 / (1 + Math.Exp(-control));
            var homeShare = Math.Clamp(baseHomeShare + NextCentered(random) * _parameters.PossessionNoisePerMinute, 0.05, 0.95);
            var homeHasBall = random.NextDouble() < homeShare;
            if (homeHasBall) homePossession++;

            var attacking = homeHasBall ? home : away;
            var defending = homeHasBall ? away : home;
            var quality = TeamScoringQuality(attacking);
            var keeperQuality = GoalkeeperQuality(defending);
            var ratingGap = homeHasBall ? homeRating - awayRating : awayRating - homeRating;
            var playerGap = attacking.Active.Count - defending.Active.Count;
            var probability = Math.Clamp(_parameters.GoalProbabilityPerPossessionMinute
                    * Math.Exp(ratingGap * _parameters.ChanceImpactPerRatingPoint)
                    * Math.Exp(playerGap * _parameters.PossessionPerPlayerAdvantage)
                    * quality / keeperQuality,
                _parameters.MinimumGoalProbability, _parameters.MaximumGoalProbability);

            if (random.NextDouble() < probability)
            {
                var scorer = SelectScorer(attacking, random);
                if (homeHasBall) homeGoals++; else awayGoals++;
                events.Add(new MatchEvent(minute, homeHasBall ? TeamSide.Home : TeamSide.Away, MatchEventType.Goal, scorer.Id));
            }

            if (random.NextDouble() < FoulProbability(defending))
            {
                var fouler = SelectFouler(defending, random);
                events.Add(new MatchEvent(minute, homeHasBall ? TeamSide.Away : TeamSide.Home, MatchEventType.Foul, fouler.Id));
                ApplyCard(fouler, defending, homeHasBall ? TeamSide.Away : TeamSide.Home, minute, random, events);

                if (random.NextDouble() < _parameters.PenaltyProbabilityPerFoul)
                {
                    var taker = SelectScorer(attacking, random);
                    if (random.NextDouble() < _parameters.PenaltyConversionProbability)
                    {
                        if (homeHasBall) homeGoals++; else awayGoals++;
                        events.Add(new MatchEvent(minute, homeHasBall ? TeamSide.Home : TeamSide.Away, MatchEventType.PenaltyGoal, taker.Id));
                    }
                    else
                    {
                        events.Add(new MatchEvent(minute, homeHasBall ? TeamSide.Home : TeamSide.Away, MatchEventType.PenaltyMissed, taker.Id));
                    }
                }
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

    private double TeamScoringQuality(TeamState team)
    {
        var outfield = team.ActivePlayers.Where(p => p.Id != team.GoalkeeperId).ToArray();
        if (outfield.Length == 0) return 0.75;
        return Math.Clamp(outfield.Select(PlayerScoringQuality).OrderDescending().Take(5).Average(), 0.75, 1.25);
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

    private double GoalkeeperQuality(TeamState team)
    {
        var keeper = team.ActivePlayers.Single(p => p.Id == team.GoalkeeperId);
        if (!IsGoalkeeper(keeper.Position)) return _parameters.EmergencyGoalkeeperFactor;
        var minutes = PositiveOrZero(keeper.Stats?.Minutes);
        var savesPer90 = Per90(keeper.Stats?.Saves, minutes, _parameters.LeagueSavesPer90);
        var shrunk = (savesPer90 * minutes + _parameters.LeagueSavesPer90 * _parameters.ScoringRatePriorMinutes)
            / (minutes + _parameters.ScoringRatePriorMinutes);
        return Math.Clamp(1 + (shrunk - _parameters.LeagueSavesPer90) * _parameters.GoalkeeperSaveImpactPerSave, 0.85, 1.15);
    }

    private double FoulProbability(TeamState defending)
    {
        var players = defending.ActivePlayers.Where(p => p.Id != defending.GoalkeeperId).ToArray();
        if (players.Length == 0) return 0;
        var rates = players.Select(p =>
        {
            var minutes = PositiveOrZero(p.Stats?.Minutes);
            var foulRate = Per90(p.Stats?.Fouls, minutes, _parameters.LeagueFoulsPer90);
            var tackleRate = Per90(p.Stats?.Tackles, minutes, _parameters.LeagueTacklesPer90);
            var prior = _parameters.ScoringRatePriorMinutes;
            var foulShrunk = (foulRate * minutes + _parameters.LeagueFoulsPer90 * prior) / (minutes + prior);
            var tackleShrunk = (tackleRate * minutes + _parameters.LeagueTacklesPer90 * prior) / (minutes + prior);
            return Math.Clamp(1 + (foulShrunk - _parameters.LeagueFoulsPer90) * _parameters.FoulRateImpact
                - (tackleShrunk - _parameters.LeagueTacklesPer90) * _parameters.FoulRateImpact * _parameters.TacklesReduceFoulRateFactor, 0.65, 1.35);
        }).Average();
        var playerCountFactor = players.Length / 10.0;
        return Math.Clamp(_parameters.FoulProbabilityPerMinute * rates * playerCountFactor, 0, 0.8);
    }

    private PlayerInput SelectFouler(TeamState team, SeededRandom random)
    {
        var players = team.ActivePlayers.Where(p => p.Id != team.GoalkeeperId).ToArray();
        var weights = players.Select(p =>
        {
            var minutes = PositiveOrZero(p.Stats?.Minutes);
            var observed = Per90(p.Stats?.Fouls, minutes, _parameters.LeagueFoulsPer90);
            var shrunk = (observed * minutes + _parameters.LeagueFoulsPer90 * _parameters.ScoringRatePriorMinutes)
                / (minutes + _parameters.ScoringRatePriorMinutes);
            return PositionFoulWeight(p.Position) * Math.Clamp(shrunk / Math.Max(_parameters.LeagueFoulsPer90, 0.01), 0.5, 1.8);
        }).ToArray();
        return SelectWeighted(players, weights, random);
    }

    private void ApplyCard(PlayerInput fouler, TeamState team, TeamSide side, int minute, SeededRandom random, List<MatchEvent> events)
    {
        var priorYellow = team.YellowCards.GetValueOrDefault(fouler.Id);
        if (random.NextDouble() < _parameters.DirectRedProbabilityPerFoul)
        {
            events.Add(new MatchEvent(minute, side, MatchEventType.RedCard, fouler.Id));
            Dismiss(fouler, team);
            return;
        }

        var yellowProbability = priorYellow == 0 ? _parameters.DefaultYellowCardProbability : _parameters.SecondYellowCardProbability;
        if (random.NextDouble() >= yellowProbability) return;
        team.YellowCards[fouler.Id] = priorYellow + 1;
        events.Add(new MatchEvent(minute, side, MatchEventType.YellowCard, fouler.Id));
        if (priorYellow > 0)
        {
            events.Add(new MatchEvent(minute, side, MatchEventType.RedCard, fouler.Id));
            Dismiss(fouler, team);
        }
    }

    private static void Dismiss(PlayerInput player, TeamState team)
    {
        team.Active.Remove(player.Id);
        if (team.GoalkeeperId != player.Id) return;
        var replacement = team.ActivePlayers
            .OrderBy(p => EmergencyKeeperPriority(p.Position))
            .ThenBy(p => p.Id)
            .First();
        team.GoalkeeperId = replacement.Id;
    }

    private PlayerInput SelectScorer(TeamState team, SeededRandom random)
    {
        var players = team.ActivePlayers.Where(p => p.Id != team.GoalkeeperId).ToArray();
        if (players.Length == 0) return team.ActivePlayers.Single(p => p.Id == team.GoalkeeperId);
        var weights = players.Select(p => PositionScoringWeight(p.Position) * PlayerScoringQuality(p)).ToArray();
        return SelectWeighted(players, weights, random);
    }

    private static PlayerInput SelectWeighted(PlayerInput[] players, double[] weights, SeededRandom random)
    {
        var value = random.NextDouble() * weights.Sum();
        for (var i = 0; i < players.Length; i++)
        {
            value -= weights[i];
            if (value <= 0) return players[i];
        }
        return players[^1];
    }

    private static double PositionScoringWeight(string position) => position.ToUpperInvariant() switch
    {
        "ST" or "CF" => 3.0, "LW" or "RW" => 1.8, "CAM" or "AM" => 1.4,
        "LM" or "RM" => 1.0, "CM" => 0.7, "CDM" or "DM" => 0.4,
        "LB" or "RB" or "LWB" or "RWB" => 0.35, "CB" => 0.3, _ => 0.3
    };

    private static double PositionFoulWeight(string position) => position.ToUpperInvariant() switch
    {
        "CB" or "CDM" or "DM" => 1.35, "LB" or "RB" or "LWB" or "RWB" => 1.2,
        "CM" or "LM" or "RM" => 1.0, "ST" or "CF" or "LW" or "RW" => 0.65, _ => 0.4
    };

    private static int EmergencyKeeperPriority(string position) => position.ToUpperInvariant() switch
    {
        "CB" => 0, "CDM" or "DM" => 1, "LB" or "RB" or "LWB" or "RWB" => 2,
        "CM" or "LM" or "RM" => 3, _ => 4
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

    private sealed class TeamState
    {
        private readonly Dictionary<int, PlayerInput> _players;

        public TeamState(TeamInput team)
        {
            Input = team;
            _players = team.Players.ToDictionary(p => p.Id);
            Active = team.Players.Select(p => p.Id).ToHashSet();
            GoalkeeperId = team.Players.Single(p => IsGoalkeeper(p.Position)).Id;
        }

        public TeamInput Input { get; }
        public HashSet<int> Active { get; }
        public Dictionary<int, int> YellowCards { get; } = new();
        public int GoalkeeperId { get; set; }
        public IEnumerable<PlayerInput> ActivePlayers => Active.Select(id => _players[id]);
    }
}
