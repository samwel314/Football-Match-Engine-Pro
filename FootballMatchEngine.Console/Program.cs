using FootballMatchEngine;

var simulator = new MatchSimulator();

// صاحب الأرض: 3 تبديلات. الضيف: من غير.
var home = CreateTeam(1, [new(60, 11, 12), new(70, 10, 13), new(80, 6, 14)]);
var away = CreateTeam(101, []);

// 1) ماتش واحد بالتفاصيل (غيّر الـ seed وشوف ماتش تاني)
var match = simulator.Simulate(new MatchInput(12345, home, away));
Console.WriteLine($"{match.Score.Home} - {match.Score.Away} | Possession {match.Possession.Home}% - {match.Possession.Away}%");

foreach (var e in match.Events.Where(e => e.Type != MatchEventType.Foul))
{
    var details = e.Type == MatchEventType.Substitution
        ? $"in {e.InId}, out {e.OutId}"
        : $"player {e.PlayerId}";
    Console.WriteLine($"{e.Minute,2}' {e.Team,-4} {e.Type,-13} {details}");
}

foreach (var s in match.SkippedSubstitutions)
    Console.WriteLine($"{s.Minute}' skipped {s.InId}: {s.Reason}");

// 2) هل التبديلات بتفرق؟
Run("From bench: 3 subs", home);
Run("No subs", home with { Substitutions = [] });

void Run(string title, TeamInput team)
{
    const int n = 20_000;
    var results = Enumerable.Range(1, n)
        .Select(seed => simulator.Simulate(new MatchInput(seed, team, away)))
        .ToList();

    double Percent(MatchResultKind kind) => results.Count(r => r.Result == kind) * 100.0 / n;

    Console.WriteLine($"\n{title}: Win {Percent(MatchResultKind.HomeWin):F1}% | Draw {Percent(MatchResultKind.Draw):F1}% | Loss {Percent(MatchResultKind.AwayWin):F1}%");
    Console.WriteLine($"Goals for {results.Average(r => r.Score.Home):F2}, against {results.Average(r => r.Score.Away):F2}");
}

static TeamInput CreateTeam(int firstId, SubstitutionInput[] subs)
{
    string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];

    PlayerStats Stats(string position) => new()
    {
        Minutes = 1800,
        Rating = 6.9,
        AccuratePassesPct = 78,
        Goals = position == "GK" ? 0 : position == "ST" ? 10 : 2,
        ShotsTotal = position == "GK" ? 0 : position == "ST" ? 55 : 25
    };

    var players = positions
        .Select((p, i) => new PlayerInput(firstId + i, p, p, Stats(p)))
        .ToList();

    // الدكة: 12 جناح، 13 مهاجم، 14 وسط
    string[] benchPositions = ["RW", "ST", "CM"];
    var bench = benchPositions
        .Select((p, i) => new BenchPlayerInput(firstId + 11 + i, p, Stats(p)))
        .ToList();

    return new TeamInput("4-3-3",
        new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed),
        players, bench, subs);
}
