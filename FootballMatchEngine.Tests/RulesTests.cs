using FootballMatchEngine;
using Xunit;

public class RulesTests
{
    private static readonly IReadOnlyList<MatchOutput> Matches = Run(50_000);

    [Fact]
    public void Sent_off_player_never_appears_again()
    {
        var redCards = 0;
        foreach (var match in Matches)
        {
            var sentOff = new HashSet<int>();
            foreach (var e in match.Events) // بترتيب حدوثها
            {
                int?[] ids = [e.PlayerId, e.AssistId, e.OutId, e.InId];
                Assert.True(!ids.Any(id => id is { } x && sentOff.Contains(x)),
                    $"Sent-off player in {e.Type} at minute {e.Minute}");

                if (e.Type == MatchEventType.RedCard)
                {
                    sentOff.Add(e.PlayerId!.Value);
                    redCards++;
                }
            }
        }
        Assert.True(redCards > 0, "No red cards to test");
    }

    [Fact]
    public void Second_yellow_is_followed_by_red_in_same_minute()
    {
        var secondYellows = 0;
        foreach (var match in Matches)
        {
            var booked = new HashSet<int>();
            var events = match.Events;
            for (var i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Type != MatchEventType.YellowCard || booked.Add(e.PlayerId!.Value))
                    continue;

                secondYellows++;
                Assert.True(events.Skip(i + 1).Any(r => r.Type == MatchEventType.RedCard
                    && r.PlayerId == e.PlayerId && r.Minute == e.Minute),
                    $"Second yellow without red at minute {e.Minute}");
            }
        }
        Assert.True(secondYellows > 0, "No second yellows to test");
    }

    [Fact]
    public void Every_penalty_follows_an_opponent_foul_in_same_minute()
    {
        var penalties = 0;
        foreach (var match in Matches)
        {
            var events = match.Events;
            for (var i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Type is not (MatchEventType.PenaltyGoal or MatchEventType.PenaltyMissed))
                    continue;

                penalties++;
                Assert.True(events.Take(i).Any(f => f.Type == MatchEventType.Foul
                    && f.Team != e.Team && f.Minute == e.Minute),
                    $"Penalty without foul at minute {e.Minute}");
            }
        }
        Assert.True(penalties > 0, "No penalties to test");
    }

    [Fact]
    public void Score_equals_goal_events()
    {
        foreach (var match in Matches)
        {
            int Goals(TeamSide side) => match.Events.Count(e => e.Team == side
                && e.Type is MatchEventType.Goal or MatchEventType.PenaltyGoal);

            Assert.Equal(match.Score.Home, Goals(TeamSide.Home));
            Assert.Equal(match.Score.Away, Goals(TeamSide.Away));
        }
    }

    [Fact]
    public void Early_red_card_hurts_the_team()
    {
        int sample = 0, shortTeamWins = 0, opponentWins = 0;
        foreach (var match in Matches)
        {
            var reds = match.Events.Where(e => e.Type == MatchEventType.RedCard).ToList();
            if (reds.Count != 1 || reds[0].Minute >= 30) continue;

            sample++;
            if (match.Result == MatchResultKind.Draw) continue;

            var winner = match.Result == MatchResultKind.HomeWin ? TeamSide.Home : TeamSide.Away;
            if (winner == reds[0].Team) shortTeamWins++; else opponentWins++;
        }

        Assert.True(sample > 100, $"Sample too small: {sample}");
        Assert.True(shortTeamWins < opponentWins * 0.8,
            $"10 men won {shortTeamWins}, opponent won {opponentWins}");
    }

    // فريقين بنفس المستوى، عشان أي فرق يبقى بسبب الأحداث نفسها
    private static List<MatchOutput> Run(int count)
    {
        var home = Team(1);
        var away = Team(101);
        var simulator = new MatchSimulator();

        return Enumerable.Range(1, count)
            .Select(seed => simulator.Simulate(new MatchInput(seed, home, away)))
            .ToList();
    }

    private static TeamInput Team(int firstId)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
        var stats = new PlayerStats { Minutes = 1800, Rating = 6.9, AccuratePassesPct = 78 };

        var players = positions
            .Select((p, i) => new PlayerInput(firstId + i, p, p, stats))
            .ToArray();

        return new TeamInput(
            "4-3-3",
            new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed),
            players,
            [new BenchPlayerInput(firstId + 11, "RW", stats)],
            [new SubstitutionInput(60, firstId + 10, firstId + 11)]);
    }
}
