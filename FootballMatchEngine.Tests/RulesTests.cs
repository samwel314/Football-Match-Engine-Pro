using FootballMatchEngine;
using Xunit;

public class TacticsTests
{
    private const int MatchesPerPair = 1_000;
    private static readonly MatchSimulator Simulator = new();

    // 3 mentality × 3 pressing × 3 passing = 27
    private static readonly TacticsInput[] All =
        (from m in Enum.GetValues<Mentality>()
         from pr in Enum.GetValues<Pressing>()
         from pa in Enum.GetValues<PassingStyle>()
         select new TacticsInput(m, pr, pa)).ToArray();

    [Fact]
    public void No_tactic_dominates()
    {
        foreach (var tactic in All)
        {
            var scores = All.Select(other => Score(tactic, other)).ToList();

            Assert.True(scores.Average() > 0.43 && scores.Average() < 0.57, $"{tactic}: average {scores.Average():F3}");
            Assert.True(scores.Min() < 0.49, $"{tactic} has no bad matchup");
        }
    }

    [Fact]
    public void Attacking_means_more_goals_than_defensive()
    {
        double Goals(Mentality m) => Run(T(m), T(m)).Average(r => r.Score.Home + r.Score.Away);

        Assert.True(Goals(Mentality.Attacking) > Goals(Mentality.Defensive) + 1);
    }

    [Fact]
    public void Long_passing_beats_high_pressing_better_than_short()
    {
        var press = T(pressing: Pressing.High);

        Assert.True(Score(T(passing: PassingStyle.Long), press) > Score(T(passing: PassingStyle.Short), press));
    }

    private static TacticsInput T(Mentality mentality = Mentality.Balanced,
        Pressing pressing = Pressing.Medium, PassingStyle passing = PassingStyle.Mixed) => new(mentality, pressing, passing);

    // نصيب الفريق الأول: الفوز = 1 والتعادل = 0.5
    private static double Score(TacticsInput home, TacticsInput away) => Run(home, away)
        .Average(r => r.Result == MatchResultKind.HomeWin ? 1 : r.Result == MatchResultKind.Draw ? 0.5 : 0);

    private static IEnumerable<MatchOutput> Run(TacticsInput home, TacticsInput away)
    {
        var homeTeam = Team(1, home);
        var awayTeam = Team(101, away);
        return Enumerable.Range(1, MatchesPerPair)
            .Select(seed => Simulator.Simulate(new MatchInput(seed, homeTeam, awayTeam)));
    }

    private static TeamInput Team(int firstId, TacticsInput tactics)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
        var stats = new PlayerStats { Minutes = 1800, Rating = 6.9, AccuratePassesPct = 78 };
        var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p, stats)).ToArray();
        return new TeamInput("4-3-3", tactics, players, [], []);
    }
}
