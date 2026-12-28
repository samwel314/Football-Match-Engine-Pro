using FootballMatchEngine;

public class StrengthTests
{
    private const int Count = 20_000;
    private static readonly TeamInput Opponent = Team(101);
    private static readonly (double For, double Against, double Possession) Normal = Play(Team(1));

    [Fact]
    public void Better_defenders_concede_less()
    {
        var result = Play(Team(1, "LB", "CB", "RB"));

        Assert.True(result.Against < Normal.Against * 0.85, $"{Normal.Against:F2} -> {result.Against:F2}");
    }

    [Fact]
    public void Better_attackers_score_more()
    {
        var result = Play(Team(1, "LW", "ST", "RW"));

        Assert.True(result.For > Normal.For * 1.15, $"{Normal.For:F2} -> {result.For:F2}");
    }

    [Fact]
    public void Better_midfield_has_more_possession()
    {
        var result = Play(Team(1, "CM"));

        Assert.True(result.Possession > Normal.Possession + 3, $"{Normal.Possession:F1} -> {result.Possession:F1}");
    }

    private static (double For, double Against, double Possession) Play(TeamInput team)
    {
        var simulator = new MatchSimulator();
        var matches = Enumerable.Range(1, Count)
            .Select(seed => simulator.Simulate(new MatchInput(seed, team, Opponent))).ToList();

        return (matches.Average(m => m.Score.Home), matches.Average(m => m.Score.Away), matches.Average(m => m.Possession.Home));
    }

    // اللاعيبة اللي في المراكز المقواة تقييمهم 7.9 والباقي 6.9
    private static TeamInput Team(int firstId, params string[] boosted)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
        var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p,
            new PlayerStats { Minutes = 1800, Rating = boosted.Contains(p) ? 7.9 : 6.9, AccuratePassesPct = 78 })).ToArray();

        return new TeamInput("4-3-3", new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed), players, [], []);
    }
}

