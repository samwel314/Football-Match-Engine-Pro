using FootballMatchEngine;
using Xunit;

public class StoryTests
{
    private const int Count = 5_000;
    private static readonly List<MatchOutput> Matches = Run();

    [Fact]
    public void Shots_saves_and_corners_are_realistic()
    {
        double PerMatch(params MatchEventType[] types) =>
            Matches.Sum(m => m.Events.Count(e => types.Contains(e.Type))) / (double)Count;

        var shots = PerMatch(MatchEventType.Goal, MatchEventType.ShotSaved, MatchEventType.ShotMissed);
        var saves = PerMatch(MatchEventType.ShotSaved);
        var corners = PerMatch(MatchEventType.Corner);

        Assert.True(shots > 20 && shots < 28, $"Shots {shots:F1}");
        Assert.True(saves > 5 && saves < 8, $"Saves {saves:F1}");
        Assert.True(corners > 8 && corners < 12, $"Corners {corners:F1}");
    }

    [Fact]
    public void Nobody_assists_himself()
    {
        var goals = Matches.SelectMany(m => m.Events).Where(e => e.Type == MatchEventType.Goal);

        Assert.True(goals.All(g => g.AssistId != g.PlayerId), "Scorer assisted himself");
    }

    private static List<MatchOutput> Run()
    {
        var simulator = new MatchSimulator();
        var home = Team(1);
        var away = Team(101);
        return Enumerable.Range(1, Count).Select(seed => simulator.Simulate(new MatchInput(seed, home, away))).ToList();
    }

    private static TeamInput Team(int firstId)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
        var stats = new PlayerStats { Minutes = 1800, Rating = 6.9, AccuratePassesPct = 78 };
        var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p, stats)).ToArray();
        return new TeamInput("4-3-3", new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed), players, [], []);
    }
}
