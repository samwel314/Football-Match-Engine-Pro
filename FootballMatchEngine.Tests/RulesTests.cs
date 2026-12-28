using FootballMatchEngine;
using Xunit;

public class SubstitutionTests
{
    private static readonly MatchSimulator Simulator = new();

    [Fact]
    public void Players_appear_only_while_on_the_pitch()
    {
        var home = Team(1, subs: 5, benchRating: 6.9);
        var away = Team(101, subs: 5, benchRating: 6.9);

        foreach (var match in Run(home, away, 10_000))
        {
            var out_ = new HashSet<int>();
            // البدلاء (id رقم 12 لـ 16) مش في الملعب في الأول
            var waiting = home.Bench.Concat(away.Bench).Select(p => p.Id).ToHashSet();

            foreach (var e in match.Events)
            {
                if (e.Type == MatchEventType.Substitution)
                {
                    Assert.True(!out_.Contains(e.OutId!.Value), "Player left twice");
                    out_.Add(e.OutId!.Value);
                    waiting.Remove(e.InId!.Value);
                    continue;
                }

                var id = e.PlayerId!.Value;
                Assert.True(!out_.Contains(id), $"Substituted player in {e.Type}");
                Assert.True(!waiting.Contains(id), $"Bench player in {e.Type}");
            }
        }
    }

    [Fact]
    public void Every_requested_substitution_is_done_or_skipped()
    {
        foreach (var match in Run(Team(1, 5, 6.9), Team(101, 5, 6.9), 10_000))
        {
            var done = match.Events.Count(e => e.Type == MatchEventType.Substitution);
            Assert.Equal(10, done + match.SkippedSubstitutions.Count);
        }
    }

    [Fact]
    public void Fresh_players_improve_the_team()
    {
        var opponent = Team(101, subs: 0, benchRating: 6.9);
        var without = Run(Team(1, 0, 6.9), opponent, 20_000);
        var with = Run(Team(1, 5, 6.9), opponent, 20_000);

        Assert.True(Points(with) > Points(without), $"with {Points(with)}, without {Points(without)}");
    }

    [Fact]
    public void Playing_out_of_position_hurts()
    {
        var normal = Team(1, 0, 6.9);
        var wrong = normal with
        {
            Players = normal.Players.Select(p => p.Position == "GK" ? p : p with { NaturalPosition = p.Position == "ST" ? "CB" : "ST" }).ToList()
        };
        var opponent = Team(101, 0, 6.9);

        Assert.True(Points(Run(wrong, opponent, 10_000)) < Points(Run(normal, opponent, 10_000)));
    }

    [Fact]
    public void Invalid_plan_is_rejected()
    {
        var home = Team(1, 0, 6.9) with { Substitutions = [new SubstitutionInput(60, 999, 12)] };

        Assert.Throws<ArgumentException>(() => Simulator.Simulate(new MatchInput(1, home, Team(101, 0, 6.9))));
    }

    // نقاط الدوري لصاحب الأرض
    private static int Points(List<MatchOutput> matches) => matches.Sum(m =>
        m.Result == MatchResultKind.HomeWin ? 3 : m.Result == MatchResultKind.Draw ? 1 : 0);

    private static List<MatchOutput> Run(TeamInput home, TeamInput away, int count) =>
        Enumerable.Range(1, count).Select(seed => Simulator.Simulate(new MatchInput(seed, home, away))).ToList();

    private static TeamInput Team(int firstId, int subs, double benchRating)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
        PlayerStats Stats(double rating) => new() { Minutes = 1800, Rating = rating, AccuratePassesPct = 78 };

        var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p, Stats(6.9))).ToList();
        // البدلاء بيدخلوا مكان آخر 5 لاعيبة
        var bench = Enumerable.Range(0, 5)
            .Select(i => new BenchPlayerInput(firstId + 11 + i, positions[6 + i], Stats(benchRating))).ToList();
        var plan = Enumerable.Range(0, subs)
            .Select(i => new SubstitutionInput(60, firstId + 6 + i, firstId + 11 + i)).ToList();

        return new TeamInput("4-3-3", new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed), players, bench, plan);
    }
}
