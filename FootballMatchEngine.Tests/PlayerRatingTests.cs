using FootballMatchEngine;
using Xunit;

public class PlayerRatingTests
{
    [Fact]
    public void Substitute_with_less_than_ten_minutes_has_no_match_rating()
    {
        var simulator = CreateSimulator(6);
        var output = simulator.Simulate(CreateMatch(17));

        var lateHomeSub = Assert.Single(output.Players, p => p.PlayerId == 14);
        var lateAwaySub = Assert.Single(output.Players, p => p.PlayerId == 106);

        Assert.Equal(6, lateHomeSub.MinutesPlayed);
        Assert.Null(lateHomeSub.MatchRating);
        Assert.Equal(6, lateAwaySub.MinutesPlayed);
        Assert.Null(lateAwaySub.MatchRating);
    }

    [Fact]
    public void Player_with_exactly_ten_minutes_receives_a_match_rating()
    {
        var simulator = CreateSimulator(10);
        var output = simulator.Simulate(CreateMatch(17));

        var lateSub = Assert.Single(output.Players, p => p.PlayerId == 14);
        Assert.Equal(10, lateSub.MinutesPlayed);
        Assert.NotNull(lateSub.MatchRating);
    }

    private static MatchSimulator CreateSimulator(int addedMinutes) => new(new SimulationParameters
    {
        MinAddedMinutes = addedMinutes,
        MaxAddedMinutes = addedMinutes,
        InjuryPerTeamMinute = 0
    });

    private static MatchInput CreateMatch(long seed)
    {
        var home = CreateTeam(1, 14, 10, "LW");
        var away = CreateTeam(121, 106, 130, "CB");
        return new MatchInput(seed, home, away);
    }

    private static TeamInput CreateTeam(int firstId, int benchId, int outId, string benchPosition)
    {
        string[] positions = ["GK", "RB", "CB", "CB", "LB", "CM", "CM", "RW", "CAM", "LW", "ST"];
        var players = positions.Select((position, i) => new PlayerInput(firstId + i, position, position)).ToArray();
        return new TeamInput("4-3-3",
            new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed),
            players,
            [new BenchPlayerInput(benchId, benchPosition)],
            [new SubstitutionInput(90, outId, benchId)]);
    }
}

