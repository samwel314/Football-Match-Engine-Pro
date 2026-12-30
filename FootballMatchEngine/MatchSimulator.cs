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
        // A separate stream, so story events never change who wins
        var story = new SeededRandom(input.Seed ^ 0x5EED5708);
        var home = new TeamState(input.Home, TeamSide.Home);
        var away = new TeamState(input.Away, TeamSide.Away);
        var homePossession = 0;
        var homeGoals = 0;
        var awayGoals = 0;
        var events = new List<MatchEvent>();
        var skipped = new List<SkippedSubstitution>();

        // Form and added time come from their own streams
        SetForm(home, input.Seed);
        SetForm(away, input.Seed);
        var extra = new SeededRandom(input.Seed ^ 0x7A11);
        var added = _parameters.MinAddedMinutes + (int)(extra.NextDouble() * (_parameters.MaxAddedMinutes - _parameters.MinAddedMinutes + 1));
        var lastMinute = _parameters.MatchMinutes + added;
        var homeStart = Strength(home, 0);
        var awayStart = Strength(away, 0);

        for (var minute = 1; minute <= lastMinute; minute++)
        {
            ApplySubstitutions(home, minute, events, skipped);
            ApplySubstitutions(away, minute, events, skipped);
            MaybeInjure(home, minute, extra, events);
            MaybeInjure(away, minute, extra, events);

            // Recalculated every minute: who is on the pitch, and how tired they are
            var homeLines = Strength(home, minute);
            var awayLines = Strength(away, minute);

            // Midfield decides who has the ball
            var control = (homeLines.Midfield - awayLines.Midfield) * _parameters.PossessionPerRatingPoint
                + (TeamPassing(home) - TeamPassing(away)) * _parameters.PossessionPerPassPoint
                + (home.OnPitch.Count - away.OnPitch.Count) * _parameters.PossessionPerPlayerAdvantage
                + TacticalControl(home, away) - TacticalControl(away, home)
                + _parameters.HomeAdvantage;
            var baseHomeShare = 1 / (1 + Math.Exp(-control));
            var homeShare = Math.Clamp(baseHomeShare + NextCentered(random) * _parameters.PossessionNoisePerMinute, 0.05, 0.95);
            var homeHasBall = random.NextDouble() < homeShare;
            if (homeHasBall) homePossession++;

            var attacking = homeHasBall ? home : away;
            var defending = homeHasBall ? away : home;
            // Attack against the opponent's defence decides the quality of chances
            var ratingGap = homeHasBall ? homeLines.Attack - awayLines.Defence : awayLines.Attack - homeLines.Defence;
            var playerGap = attacking.OnPitch.Count - defending.OnPitch.Count;
            var probability = Math.Clamp(_parameters.GoalProbabilityPerPossessionMinute
                    * Math.Exp(ratingGap * _parameters.ChanceImpactPerRatingPoint)
                    * Math.Exp(playerGap * _parameters.PossessionPerPlayerAdvantage)
                    * TeamScoringQuality(attacking) / GoalkeeperQuality(defending)
                    * TacticalChance(attacking, defending),
                _parameters.MinimumGoalProbability, _parameters.MaximumGoalProbability);

            // Late in the match the losing side pushes forward and leaves space behind
            var lead = homeHasBall ? homeGoals - awayGoals : awayGoals - homeGoals;
            if (minute >= _parameters.LatePhaseMinute && lead != 0)
                probability *= lead < 0 ? _parameters.ChasingChanceMultiplier : _parameters.CounterChanceMultiplier;

            AddDefensiveAction(defending, minute, story, events);

            if (random.NextDouble() < probability)
            {
                var scorer = SelectScorer(attacking, minute, random);
                if (homeHasBall) homeGoals++; else awayGoals++;
                events.Add(new MatchEvent(minute, attacking.Side, MatchEventType.Goal, scorer.Id, SelectAssist(attacking, scorer, story)));
            }
            else
            {
                AddShot(attacking, minute, probability / _parameters.GoalProbabilityPerPossessionMinute, story, events);
            }

            if (random.NextDouble() < FoulProbability(defending))
            {
                var fouler = SelectFouler(defending, random);
                events.Add(new MatchEvent(minute, defending.Side, MatchEventType.Foul, fouler.Id));
                ApplyCard(fouler, defending, minute, random, events);

                if (random.NextDouble() < _parameters.PenaltyProbabilityPerFoul)
                {
                    var taker = SelectScorer(attacking, minute, random);
                    var scored = random.NextDouble() < _parameters.PenaltyConversionProbability;
                    if (scored && homeHasBall) homeGoals++;
                    else if (scored) awayGoals++;
                    events.Add(new MatchEvent(minute, attacking.Side,
                        scored ? MatchEventType.PenaltyGoal : MatchEventType.PenaltyMissed, taker.Id));
                }
            }
        }

        var homePercent = (int)Math.Round(100.0 * homePossession / lastMinute, MidpointRounding.AwayFromZero);
        var result = homeGoals > awayGoals ? MatchResultKind.HomeWin : homeGoals < awayGoals ? MatchResultKind.AwayWin : MatchResultKind.Draw;
        ShootoutScore? shootout = null;
        if (input.Knockout && result == MatchResultKind.Draw)
        {
            shootout = Shootout(extra);
            result = shootout.Home > shootout.Away ? MatchResultKind.HomeWin : MatchResultKind.AwayWin;
        }

        return new MatchOutput(_parameters.EngineVersion, result, new MatchScore(homeGoals, awayGoals), new Possession(homePercent, 100 - homePercent), events)
        {
            SkippedSubstitutions = skipped,
            HomeStrength = homeStart,
            Players = [.. Reports(home, events, homeGoals - awayGoals, lastMinute), .. Reports(away, events, awayGoals - homeGoals, lastMinute)],
            HomeShape = Shape(input.Home),
            AwayShape = Shape(input.Away),
            AddedMinutes = added,
            Shootout = shootout,
            AwayStrength = awayStart
        };
    }

    // ---------- Substitutions ----------

    private void ApplySubstitutions(TeamState team, int minute, List<MatchEvent> events, List<SkippedSubstitution> skipped)
    {
        foreach (var sub in team.Input.Substitutions.Where(s => s.Minute == minute))
        {
            var index = team.OnPitch.FindIndex(p => p.Id == sub.OutId);
            if (index < 0)
            {
                var reason = team.SentOff.Contains(sub.OutId) ? "PlayerSentOff" : "PlayerNotOnPitch";
                skipped.Add(new SkippedSubstitution(minute, team.Side, sub.OutId, sub.InId, reason));
                continue;
            }

            var full = team.SubsUsed >= _parameters.MaxSubstitutions;
            if (full || team.Used.Contains(sub.InId))
            {
                skipped.Add(new SkippedSubstitution(minute, team.Side, sub.OutId, sub.InId, full ? "NoSubstitutionsLeft" : "BenchPlayerUsed"));
                continue;
            }

            Replace(team, index, sub.InId, minute, events);
        }
    }

    private static void Replace(TeamState team, int index, int inId, int minute, List<MatchEvent> events)
    {
        var leaving = team.OnPitch[index];
        team.CloseAppearance(leaving, minute);
        var bench = team.Input.Bench.Single(p => p.Id == inId);
        // The new player takes the same position on the pitch
        var entering = new Participant(bench.Id, leaving.Position, bench.NaturalPosition, bench.Stats, minute);
        team.Used.Add(inId);
        team.SubsUsed++;
        team.OnPitch[index] = entering;

        if (leaving.Id == team.GoalkeeperId)
        {
            team.GoalkeeperId = entering.Id;
        }
        else if (IsGoalkeeper(entering.NaturalPosition))
        {
            // A real keeper arrives while an outfield player is in goal: they swap places
            var keeperIndex = team.OnPitch.FindIndex(p => p.Id == team.GoalkeeperId);
            var stand = team.OnPitch[keeperIndex];
            if (!IsGoalkeeper(stand.NaturalPosition))
            {
                team.OnPitch[keeperIndex] = stand with { Position = leaving.Position };
                team.OnPitch[index] = entering with { Position = "GK" };
                team.GoalkeeperId = entering.Id;
            }
        }

        events.Add(new MatchEvent(minute, team.Side, MatchEventType.Substitution, OutId: leaving.Id, InId: inId));
    }

    // ---------- Shots, corners, assists ----------

    private void AddShot(TeamState team, int minute, double strength, SeededRandom random, List<MatchEvent> events)
    {
        var saved = _parameters.ShotSavedPerPossessionMinute * strength;
        var missed = _parameters.ShotMissedPerPossessionMinute * strength;
        var roll = random.NextDouble();
        if (roll >= saved + missed || team.Outfield.Length == 0) return;

        var isSaved = roll < saved;
        var shooter = SelectScorer(team, minute, random);
        events.Add(new MatchEvent(minute, team.Side, isSaved ? MatchEventType.ShotSaved : MatchEventType.ShotMissed, shooter.Id));

        var cornerChance = isSaved ? _parameters.CornerAfterSaveProbability : _parameters.CornerAfterMissProbability;
        if (random.NextDouble() < cornerChance)
            events.Add(new MatchEvent(minute, team.Side, MatchEventType.Corner, SelectCreator(team.Outfield, random).Id));
    }

    private int? SelectAssist(TeamState team, Participant scorer, SeededRandom random)
    {
        var others = team.Outfield.Where(p => p.Id != scorer.Id).ToArray();
        if (others.Length == 0 || random.NextDouble() >= _parameters.AssistProbability) return null;
        return SelectCreator(others, random).Id;
    }

    private static Participant SelectCreator(Participant[] players, SeededRandom random) =>
        SelectWeighted(players, players.Select(p => CreativityWeight(p.Position)).ToArray(), random);

    private static double CreativityWeight(string position) => position.ToUpperInvariant() switch
    {
        "CAM" or "AM" => 2.2,
        "LW" or "RW" => 2.0,
        "LM" or "RM" => 1.6,
        "CM" => 1.3,
        "LB" or "RB" or "LWB" or "RWB" => 0.9,
        "ST" or "CF" => 0.8,
        "CDM" or "DM" => 0.6,
        _ => 0.25
    };

    // ---------- Ability, form, injuries, reports ----------

    private double BaseRating(PlayerStats? stats) => stats?.Ability is { } ability
        ? _parameters.LeagueRating + (ability - 70) / 20
        : Shrink(stats, stats?.Rating, _parameters.LeagueRating);

    /// <summary>Form for this match, in rating points. Can be shown to the user before kick-off.</summary>
    public double GetForm(long seed, int playerId)
    {
        var random = new SeededRandom(unchecked(seed * 1_000_003 + playerId));
        return (random.NextDouble() + random.NextDouble() - 1) * _parameters.FormRange;
    }

    private void SetForm(TeamState team, long seed)
    {
        foreach (var id in team.Input.Players.Select(p => p.Id).Concat(team.Input.Bench.Select(p => p.Id)))
            team.Form[id] = GetForm(seed, id);
    }

    private double Finishing(PlayerStats? stats)
    {
        var signal = 0.5 * ShrunkPer90(stats, stats?.Goals, _parameters.LeagueGoalsPer90) / _parameters.LeagueGoalsPer90
            + 0.5 * ShrunkPer90(stats, stats?.ShotsTotal, _parameters.LeagueShotsPer90) / _parameters.LeagueShotsPer90;
        return Math.Pow(Math.Clamp(signal, 0.2, 5), 0.9);
    }

    private void AddDefensiveAction(TeamState team, int minute, SeededRandom random, List<MatchEvent> events)
    {
        var roll = random.NextDouble();
        var players = team.Outfield;
        if (roll >= _parameters.TacklePerMinute + _parameters.InterceptionPerMinute || players.Length == 0) return;
        var player = SelectWeighted(players, players.Select(p => PositionFoulWeight(p.Position)).ToArray(), random);
        events.Add(new MatchEvent(minute, team.Side,
            roll < _parameters.TacklePerMinute ? MatchEventType.Tackle : MatchEventType.Interception, player.Id));
    }

    private void MaybeInjure(TeamState team, int minute, SeededRandom random, List<MatchEvent> events)
    {
        if (random.NextDouble() >= _parameters.InjuryPerTeamMinute) return;
        var injured = team.OnPitch[(int)(random.NextDouble() * team.OnPitch.Count)];
        events.Add(new MatchEvent(minute, team.Side, MatchEventType.Injury, injured.Id));

        // Prefer a bench player with the same natural position who is not part of the plan
        var replacement = team.Input.Bench.Where(p => !team.Used.Contains(p.Id))
            .OrderBy(p => PositionGroup(p.NaturalPosition) == PositionGroup(injured.Position) ? 0 : 1)
            .ThenBy(p => team.Input.Substitutions.Any(s => s.InId == p.Id) ? 1 : 0)
            .FirstOrDefault();
        if (replacement is not null && team.SubsUsed < _parameters.MaxSubstitutions)
        {
            Replace(team, team.OnPitch.IndexOf(injured), replacement.Id, minute, events);
            return;
        }

        team.CloseAppearance(injured, minute);
        team.OnPitch.Remove(injured);
        if (team.GoalkeeperId != injured.Id) return;
        var keeper = team.OnPitch.OrderBy(p => EmergencyKeeperPriority(p.Position)).ThenBy(p => p.Id).First();
        team.OnPitch[team.OnPitch.IndexOf(keeper)] = keeper with { Position = "GK" };
        team.GoalkeeperId = keeper.Id;
    }

    private IEnumerable<PlayerReport> Reports(TeamState team, List<MatchEvent> events, int goalDifference, int lastMinute)
    {
        var played = team.Input.Players.Select(p => (p.Id, p.Stats, Position: p.Position))
            .Concat(team.Input.Bench.Where(p => team.Used.Contains(p.Id)).Select(p => (p.Id, p.Stats, Position: p.NaturalPosition)));
        var conceded = events.Count(e => e.Team != team.Side && e.Type is MatchEventType.Goal or MatchEventType.PenaltyGoal);
        var saves = events.Count(e => e.Team != team.Side && e.Type == MatchEventType.ShotSaved);

        foreach (var (id, stats, position) in played)
        {
            var minutesPlayed = team.MinutesPlayed(id, lastMinute);
            var exposure = Math.Clamp(minutesPlayed / (double)lastMinute, 0, 1);
            var rating = 6.4 + Math.Sign(goalDifference) * 0.3 * exposure + team.Form.GetValueOrDefault(id) * exposure
                + (BaseRating(stats) - _parameters.LeagueRating) * 0.5;
            foreach (var e in events)
            {
                if (e.AssistId == id) rating += 0.6;
                if (e.PlayerId != id) continue;
                rating += e.Type switch
                {
                    MatchEventType.Goal or MatchEventType.PenaltyGoal => 1.0,
                    MatchEventType.ShotSaved => 0.1,
                    MatchEventType.Tackle or MatchEventType.Interception => 0.12,
                    MatchEventType.Foul => -0.08,
                    MatchEventType.YellowCard => -0.4,
                    MatchEventType.RedCard => -1.5,
                    MatchEventType.PenaltyMissed => -0.8,
                    _ => 0
                };
            }

            var group = PositionGroup(position);
            if (group == "GK") rating += (saves * 0.25 - conceded * 0.4) * exposure;
            else if (group == "DEF") rating += (conceded == 0 ? 0.6 : -conceded * 0.25) * exposure;

            var ability = stats?.Ability ?? 70 + (BaseRating(stats) - _parameters.LeagueRating) * 20;
            double? matchRating = minutesPlayed < _parameters.MinimumRatedMinutes
                ? null
                : Math.Round(Math.Clamp(rating, 3, 10), 1);
            yield return new PlayerReport(id, team.Side, Math.Round(ability), Math.Round(team.Form.GetValueOrDefault(id) * 20, 1), minutesPlayed, matchRating);
        }
    }

    private static string Shape(TeamInput team) => string.Join("-", new[] { "DEF", "MID", "FWD" }
        .Select(g => team.Players.Count(p => PositionGroup(p.Position) == g)));

    private ShootoutScore Shootout(SeededRandom random)
    {
        int home = 0, away = 0;
        for (var round = 1; ; round++)
        {
            if (random.NextDouble() < _parameters.PenaltyConversionProbability) home++;
            if (random.NextDouble() < _parameters.PenaltyConversionProbability) away++;
            if (round >= 5 && home != away) return new ShootoutScore(home, away);
        }
    }

    // ---------- Tactics ----------

    private double TacticalControl(TeamState team, TeamState opponent)
    {
        var tactics = team.Input.Tactics;
        var control = tactics.Pressing switch
        {
            Pressing.High => _parameters.PressingControlBonus,
            Pressing.Low => -_parameters.PressingControlBonus,
            _ => 0
        };

        if (tactics.Passing == PassingStyle.Short)
            control += _parameters.ShortPassingControlBonus
                + (TeamPassing(team) - _parameters.LeaguePassAccuracy) * _parameters.ShortPassingControlPerPassPoint;
        else if (tactics.Passing == PassingStyle.Long)
            control -= _parameters.LongPassingControlPenalty;

        // High pressing hurts a team that builds up with short passes
        if (tactics.Pressing == Pressing.High && opponent.Input.Tactics.Passing == PassingStyle.Short)
            control += _parameters.HighPressAgainstShortBonus;

        return control;
    }

    private double TacticalChance(TeamState attacking, TeamState defending)
    {
        var own = attacking.Input.Tactics;
        var other = defending.Input.Tactics;
        // A team's mentality changes the chances at both ends
        var chance = MentalityMultiplier(own.Mentality) * MentalityMultiplier(other.Mentality);

        if (own.Passing == PassingStyle.Long)
        {
            chance *= _parameters.LongPassingChanceMultiplier;
            if (other.Pressing == Pressing.High) chance *= _parameters.LongBallAgainstHighPressMultiplier;
        }
        if (own.Passing == PassingStyle.Short && other.Pressing == Pressing.Low)
            chance *= _parameters.ShortAgainstLowPressChanceMultiplier;

        // Short passing with poor accuracy gives the opponent chances
        if (other.Passing == PassingStyle.Short)
            chance *= 1 + Math.Max(0, _parameters.LeaguePassAccuracy - TeamPassing(defending)) * _parameters.ShortPassingRiskPerPassPoint;

        return chance;
    }

    private double MentalityMultiplier(Mentality mentality) => mentality switch
    {
        Mentality.Attacking => _parameters.AttackingChanceMultiplier,
        Mentality.Defensive => _parameters.DefensiveChanceMultiplier,
        _ => 1
    };

    // ---------- Player and team strength ----------

    private double Fatigue(TeamState team, Participant player, int minute)
    {
        if (IsGoalkeeper(player.Position)) return 0;
        var pressing = team.Input.Tactics.Pressing switch
        {
            Pressing.High => _parameters.HighPressingFatigueMultiplier,
            Pressing.Low => _parameters.LowPressingFatigueMultiplier,
            _ => 1
        };
        return (minute - player.EnteredMinute) / 90.0 * _parameters.FatigueRatingDropPer90 * pressing;
    }

    private double PositionPenalty(Participant player)
    {
        if (string.Equals(player.Position, player.NaturalPosition, StringComparison.OrdinalIgnoreCase)) return 0;
        return PositionGroup(player.Position) == PositionGroup(player.NaturalPosition)
            ? _parameters.SameGroupPositionPenalty
            : _parameters.OtherGroupPositionPenalty;
    }

    private double Shrink(PlayerStats? stats, double? value, double prior)
    {
        if (value is not { } x || !double.IsFinite(x)) return prior;
        var minutes = PositiveOrZero(stats?.Minutes);
        var confidence = minutes / (minutes + _parameters.ScoringRatePriorMinutes);
        return confidence * x + (1 - confidence) * prior;
    }

    private double ShrunkPer90(PlayerStats? stats, double? count, double league)
    {
        var minutes = PositiveOrZero(stats?.Minutes);
        var observed = count is { } c && double.IsFinite(c) && c >= 0 && minutes > 0 ? c * 90 / minutes : league;
        return Shrink(stats, observed, league);
    }

    private TeamStrength Strength(TeamState team, int minute)
    {
        double attack = 0, midfield = 0, defence = 0, attackWeight = 0, midfieldWeight = 0, defenceWeight = 0;
        foreach (var p in team.OnPitch)
        {
            var rating = _parameters.LeagueRating + (BaseRating(p.Stats) - _parameters.LeagueRating) * _parameters.RatingSpread + team.Form.GetValueOrDefault(p.Id) - Fatigue(team, p, minute) - PositionPenalty(p);
            var w = LineWeights(p.Position);
            attack += rating * w.Attack; attackWeight += w.Attack;
            midfield += rating * w.Midfield; midfieldWeight += w.Midfield;
            defence += rating * w.Defence; defenceWeight += w.Defence;
        }

        // Average quality, plus a bonus or penalty for how crowded the line is compared with a 4-3-3.
        // Scaled by players on the pitch, because red cards are already penalised elsewhere.
        double Line(double sum, double weight, double baseline) => weight > 0
            ? sum / weight + _parameters.FormationImpact * Math.Log(weight / (baseline * team.OnPitch.Count / 11.0))
            : _parameters.LeagueRating;

        return new TeamStrength(
            Line(attack, attackWeight, Baseline.Attack),
            Line(midfield, midfieldWeight, Baseline.Midfield),
            Line(defence, defenceWeight, Baseline.Defence));
    }

    private static readonly (double Attack, double Midfield, double Defence) Baseline = SumWeights(
        "GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW");

    private static (double, double, double) SumWeights(params string[] positions)
    {
        var weights = positions.Select(LineWeights).ToArray();
        return (weights.Sum(w => w.Attack), weights.Sum(w => w.Midfield), weights.Sum(w => w.Defence));
    }

    // How much each position contributes to each line
    private static (double Attack, double Midfield, double Defence) LineWeights(string position) => position.ToUpperInvariant() switch
    {
        "GK" => (0, 0, 0.8),
        "CB" => (0.05, 0.2, 1),
        "LB" or "RB" => (0.25, 0.4, 0.8),
        "LWB" or "RWB" => (0.4, 0.5, 0.7),
        "CDM" or "DM" => (0.15, 0.8, 0.8),
        "CM" => (0.35, 1, 0.45),
        "LM" or "RM" => (0.5, 0.8, 0.35),
        "CAM" or "AM" => (0.7, 0.8, 0.15),
        "LW" or "RW" => (0.9, 0.35, 0.1),
        _ => (1, 0.2, 0.05)
    };

    private double TeamPassing(TeamState team) => team.OnPitch.Average(p =>
        Shrink(p.Stats, p.Stats?.AccuratePassesPct, _parameters.LeaguePassAccuracy));

    private double PlayerScoringQuality(Participant player)
    {
        var stats = player.Stats;
        if (stats is null) return 1;
        var goals = ShrunkPer90(stats, stats.Goals, _parameters.LeagueGoalsPer90);
        var shots = ShrunkPer90(stats, stats.ShotsTotal, _parameters.LeagueShotsPer90);
        var scoring = Math.Clamp(goals / _parameters.LeagueGoalsPer90, 0.5, 1.5) * 0.65
            + Math.Clamp(shots / _parameters.LeagueShotsPer90, 0.5, 1.5) * 0.35;
        var rating = stats.Rating is { } r ? Math.Clamp(1 + (r - _parameters.LeagueRating) * _parameters.RatingImpactPerPoint, 0.8, 1.2) : 1;
        return Math.Clamp(1 + (scoring * rating - 1) * _parameters.MaximumPlayerQualityImpact, 0.75, 1.25);
    }

    private double TeamScoringQuality(TeamState team)
    {
        var outfield = team.Outfield;
        if (outfield.Length == 0) return 0.75;
        return Math.Clamp(outfield.Select(PlayerScoringQuality).OrderDescending().Take(5).Average(), 0.75, 1.25);
    }

    private double GoalkeeperQuality(TeamState team)
    {
        var keeper = team.OnPitch.Single(p => p.Id == team.GoalkeeperId);
        if (!IsGoalkeeper(keeper.NaturalPosition)) return _parameters.EmergencyGoalkeeperFactor;
        var saves = ShrunkPer90(keeper.Stats, keeper.Stats?.Saves, _parameters.LeagueSavesPer90);
        return Math.Clamp(1 + (saves - _parameters.LeagueSavesPer90) * _parameters.GoalkeeperSaveImpactPerSave, 0.85, 1.15);
    }

    // ---------- Fouls, cards, scorers ----------

    private double FoulProbability(TeamState team)
    {
        var players = team.Outfield;
        if (players.Length == 0) return 0;
        var rate = players.Average(p => Math.Clamp(1
            + (ShrunkPer90(p.Stats, p.Stats?.Fouls, _parameters.LeagueFoulsPer90) - _parameters.LeagueFoulsPer90) * _parameters.FoulRateImpact
            - (ShrunkPer90(p.Stats, p.Stats?.Tackles, _parameters.LeagueTacklesPer90) - _parameters.LeagueTacklesPer90)
                * _parameters.FoulRateImpact * _parameters.TacklesReduceFoulRateFactor, 0.65, 1.35));
        var pressing = team.Input.Tactics.Pressing switch
        {
            Pressing.High => _parameters.HighPressingFoulMultiplier,
            Pressing.Low => _parameters.LowPressingFoulMultiplier,
            _ => 1
        };
        return Math.Clamp(_parameters.FoulProbabilityPerMinute * rate * pressing * (players.Length / 10.0), 0, 0.8);
    }

    private Participant SelectFouler(TeamState team, SeededRandom random)
    {
        var players = team.Outfield;
        var weights = players.Select(p => PositionFoulWeight(p.Position)
            * Math.Clamp(ShrunkPer90(p.Stats, p.Stats?.Fouls, _parameters.LeagueFoulsPer90) / _parameters.LeagueFoulsPer90, 0.5, 1.8)).ToArray();
        return SelectWeighted(players, weights, random);
    }

    private void ApplyCard(Participant fouler, TeamState team, int minute, SeededRandom random, List<MatchEvent> events)
    {
        if (random.NextDouble() < _parameters.DirectRedProbabilityPerFoul)
        {
            events.Add(new MatchEvent(minute, team.Side, MatchEventType.RedCard, fouler.Id));
            Dismiss(fouler, team, minute);
            return;
        }

        var booked = team.Booked.Contains(fouler.Id);
        var chance = booked ? _parameters.SecondYellowCardProbability : _parameters.DefaultYellowCardProbability;
        if (random.NextDouble() >= chance) return;

        team.Booked.Add(fouler.Id);
        events.Add(new MatchEvent(minute, team.Side, MatchEventType.YellowCard, fouler.Id));
        if (booked)
        {
            events.Add(new MatchEvent(minute, team.Side, MatchEventType.RedCard, fouler.Id));
            Dismiss(fouler, team, minute);
        }
    }

    private static void Dismiss(Participant player, TeamState team, int minute)
    {
        team.CloseAppearance(player, minute);
        team.OnPitch.Remove(player);
        team.SentOff.Add(player.Id);
        if (team.GoalkeeperId != player.Id) return;

        var replacement = team.OnPitch.OrderBy(p => EmergencyKeeperPriority(p.Position)).ThenBy(p => p.Id).First();
        team.OnPitch[team.OnPitch.IndexOf(replacement)] = replacement with { Position = "GK" };
        team.GoalkeeperId = replacement.Id;
    }

    private Participant SelectScorer(TeamState team, int minute, SeededRandom random)
    {
        var players = team.Outfield;
        if (players.Length == 0) return team.OnPitch[0];
        var weights = players.Select(p => PositionScoringWeight(p.Position) * Finishing(p.Stats)
            * Math.Exp(-0.3 * (Fatigue(team, p, minute) + PositionPenalty(p)))).ToArray();
        return SelectWeighted(players, weights, random);
    }

    private static Participant SelectWeighted(Participant[] players, double[] weights, SeededRandom random)
    {
        var value = random.NextDouble() * weights.Sum();
        for (var i = 0; i < players.Length; i++)
        {
            value -= weights[i];
            if (value <= 0) return players[i];
        }
        return players[^1];
    }

    private static string PositionGroup(string position) => position.ToUpperInvariant() switch
    {
        "GK" => "GK",
        "CB" or "LB" or "RB" or "LWB" or "RWB" => "DEF",
        "CDM" or "DM" or "CM" or "CAM" or "AM" or "LM" or "RM" => "MID",
        _ => "FWD"
    };

    private static double PositionScoringWeight(string position) => position.ToUpperInvariant() switch
    {
        "ST" or "CF" => 3.0,
        "LW" or "RW" => 1.8,
        "CAM" or "AM" => 1.4,
        "LM" or "RM" => 1.0,
        "CM" => 0.7,
        "CDM" or "DM" => 0.4,
        "LB" or "RB" or "LWB" or "RWB" => 0.35,
        _ => 0.3
    };

    private static double PositionFoulWeight(string position) => position.ToUpperInvariant() switch
    {
        "CB" or "CDM" or "DM" => 1.35,
        "LB" or "RB" or "LWB" or "RWB" => 1.2,
        "CM" or "LM" or "RM" => 1.0,
        "ST" or "CF" or "LW" or "RW" => 0.65,
        _ => 0.4
    };

    private static int EmergencyKeeperPriority(string position) => position.ToUpperInvariant() switch
    {
        "CB" => 0,
        "CDM" or "DM" => 1,
        "LB" or "RB" or "LWB" or "RWB" => 2,
        "CM" or "LM" or "RM" => 3,
        _ => 4
    };

    // ---------- Validation ----------

    private void Validate(MatchInput input)
    {
        ValidateTeam(input.Home, nameof(input.Home));
        ValidateTeam(input.Away, nameof(input.Away));
        ArgumentNullException.ThrowIfNull(input.Home.Tactics);
        ArgumentNullException.ThrowIfNull(input.Away.Tactics);
        var ids = input.Home.Players.Select(p => p.Id).Concat(input.Home.Bench.Select(p => p.Id))
            .Concat(input.Away.Players.Select(p => p.Id)).Concat(input.Away.Bench.Select(p => p.Id)).ToArray();
        if (ids.Distinct().Count() != ids.Length) throw new ArgumentException("Player IDs must be unique across both teams and benches.", nameof(input));
    }

    private void ValidateTeam(TeamInput team, string name)
    {
        if (team is null) throw new ArgumentException($"{name} is required.");
        if (team.Players is null || team.Players.Count != 11) throw new ArgumentException($"{name} must have exactly 11 starting players.");
        if (team.Players.Count(p => IsGoalkeeper(p.Position)) != 1) throw new ArgumentException($"{name} must have exactly one starting goalkeeper.");
        if (team.Bench is null || team.Substitutions is null) throw new ArgumentException($"{name} needs Bench and Substitutions lists.");
        if (team.Substitutions.Count > _parameters.MaxSubstitutions)
            throw new ArgumentException($"{name} allows at most {_parameters.MaxSubstitutions} substitutions.");

        // Walk the plan in match order, tracking who should be on the pitch
        var onPitch = team.Players.Select(p => p.Id).ToHashSet();
        var bench = team.Bench.Select(p => p.Id).ToHashSet();
        foreach (var sub in team.Substitutions.OrderBy(s => s.Minute))
        {
            if (sub.Minute < 1 || sub.Minute > _parameters.MatchMinutes)
                throw new ArgumentException($"{name}: substitution minute {sub.Minute} is out of range.");
            if (!onPitch.Remove(sub.OutId))
                throw new ArgumentException($"{name}: player {sub.OutId} would not be on the pitch at minute {sub.Minute}.");
            if (!bench.Remove(sub.InId))
                throw new ArgumentException($"{name}: player {sub.InId} is not available on the bench.");
            onPitch.Add(sub.InId);
        }
    }

    private static bool IsGoalkeeper(string position) => string.Equals(position, "GK", StringComparison.OrdinalIgnoreCase);
    private static double PositiveOrZero(double? value) => value is { } x && double.IsFinite(x) && x > 0 ? x : 0;
    private static double NextCentered(SeededRandom random) => (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5) * 2;

    // ---------- Match state ----------

    private sealed record Participant(int Id, string Position, string NaturalPosition, PlayerStats? Stats, int EnteredMinute);

    private sealed class TeamState(TeamInput input, TeamSide side)
    {
        public TeamInput Input { get; } = input;
        public TeamSide Side { get; } = side;
        public List<Participant> OnPitch { get; } = input.Players
            .Select(p => new Participant(p.Id, p.Position, p.NaturalPosition, p.Stats, 0)).ToList();
        public HashSet<int> Used { get; } = [];
        public int SubsUsed { get; set; }
        public Dictionary<int, double> Form { get; } = new();
        public Dictionary<int, int> CompletedMinutes { get; } = new();
        public HashSet<int> Booked { get; } = [];
        public HashSet<int> SentOff { get; } = [];
        public int GoalkeeperId { get; set; } = input.Players.Single(p => IsGoalkeeper(p.Position)).Id;
        public Participant[] Outfield => OnPitch.Where(p => p.Id != GoalkeeperId).ToArray();

        public void CloseAppearance(Participant player, int minute) =>
            CompletedMinutes[player.Id] = Math.Max(0, minute - player.EnteredMinute);

        public int MinutesPlayed(int playerId, int lastMinute)
        {
            if (CompletedMinutes.TryGetValue(playerId, out var minutes)) return minutes;
            var participant = OnPitch.FirstOrDefault(p => p.Id == playerId);
            return participant is null ? 0 : Math.Max(0, lastMinute - participant.EnteredMinute);
        }
    }
}
