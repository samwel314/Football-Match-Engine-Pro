using FootballMatchEngine;

var simulator = new MatchSimulator();

// غيّر الخطط دي وجرب
var balanced = new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed);
var attacking = new TacticsInput(Mentality.Attacking, Pressing.High, PassingStyle.Short);
var defensive = new TacticsInput(Mentality.Defensive, Pressing.Low, PassingStyle.Long);
var highPress = balanced with { Pressing = Pressing.High };

Run("Attacking vs Defensive", attacking, defensive);
Run("Defensive vs Defensive", defensive, defensive);
Run("Short passing vs High press", balanced with { Passing = PassingStyle.Short }, highPress);
Run("Long passing vs High press", balanced with { Passing = PassingStyle.Long }, highPress);

void Run(string title, TacticsInput homeTactics, TacticsInput awayTactics)
{
    const int n = 10_000;
    var home = CreateTeam(1, homeTactics);
    var away = CreateTeam(101, awayTactics);

    var results = Enumerable.Range(1, n)
        .Select(seed => simulator.Simulate(new MatchInput(seed, home, away)))
        .ToList();

    double Percent(MatchResultKind kind) => results.Count(r => r.Result == kind) * 100.0 / n;
    double PerMatch(MatchEventType type) => results.Sum(r => r.Events.Count(e => e.Type == type)) / (double)n;

    Console.WriteLine($"\n=== {title} ===");
    Console.WriteLine($"Win {Percent(MatchResultKind.HomeWin):F1}% | Draw {Percent(MatchResultKind.Draw):F1}% | Loss {Percent(MatchResultKind.AwayWin):F1}%");
    Console.WriteLine($"Goals {results.Average(r => r.Score.Home):F2} - {results.Average(r => r.Score.Away):F2} | Possession {results.Average(r => r.Possession.Home):F1}%");
    Console.WriteLine($"Fouls {PerMatch(MatchEventType.Foul):F1} | Yellow {PerMatch(MatchEventType.YellowCard):F2}");

    var story = simulator.Simulate(new MatchInput(7, home, away));
    Console.WriteLine($"Home: {story.HomeStrength}");
    Console.WriteLine($"Away: {story.AwayStrength}");
    Console.WriteLine($"\n=== Story: {story.Score.Home} - {story.Score.Away} ===");
    foreach (var e in story.Events.Where(e => e.Type != MatchEventType.Foul))
    {
        var assist = e.AssistId is { } id ? $" (assist {id})" : "";
        Console.WriteLine($"{e.Minute,2}' {e.Team,-4} {e.Type,-13} player {e.PlayerId}{assist}");
    }
}

static TeamInput CreateTeam(int firstId, TacticsInput tactics)
{
    string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];
    var stats = new PlayerStats { Minutes = 1800, Rating = 6.9, AccuratePassesPct = 78 };
    var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p, stats)).ToList();

    return new TeamInput("4-5-1", tactics, players, [], []);
}