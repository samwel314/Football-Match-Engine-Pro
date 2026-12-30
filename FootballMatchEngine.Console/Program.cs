using System.Text.Json;
using FootballMatchEngine;

var fx = JsonSerializer.Deserialize<List<Fixture>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures.json")))!;
var sim = new MatchSimulator();
const int N = 100;
var done = 0;

var table = new Dictionary<string, (int Games, double Real, double Sim)>();
var simGoals = new Dictionary<string, double>();
var realGoals = new Dictionary<string, int>();
var totals = new Dictionary<string, double>();
void Add<T>(Dictionary<string, T> d, string k, T v) where T : System.Numerics.INumber<T> => d[k] = d.GetValueOrDefault(k, T.Zero) + v;

foreach (var f in fx)
{
    Console.Write($"\rSimulating {++done}/{fx.Count}");
    double hp = 0, ap = 0;
    for (var seed = 1; seed <= N; seed++)
    {
        var r = sim.Simulate(new MatchInput(seed, f.Home, f.Away));
        hp += Points(r.Score.Home, r.Score.Away) / (double)N;
        ap += Points(r.Score.Away, r.Score.Home) / (double)N;
        Add(totals, "goals", (r.Score.Home + r.Score.Away) / (double)N);
        foreach (var e in r.Events)
        {
            var type = e.Type;
            if (type is MatchEventType.Goal or MatchEventType.PenaltyGoal)
                Add(simGoals, f.Names[e.PlayerId!.Value.ToString()], 1.0 / N);
            if (type is MatchEventType.Goal or MatchEventType.PenaltyGoal or MatchEventType.PenaltyMissed
                or MatchEventType.ShotSaved or MatchEventType.ShotMissed) Add(totals, "shots", 1.0 / N);
            if (type is MatchEventType.Goal or MatchEventType.PenaltyGoal or MatchEventType.ShotSaved) Add(totals, "sot", 1.0 / N);
            if (type == MatchEventType.Corner) Add(totals, "corners", 1.0 / N);
            if (type == MatchEventType.Foul) Add(totals, "fouls", 1.0 / N);
            if (type == MatchEventType.YellowCard) Add(totals, "yellow", 1.0 / N);
            if (type == MatchEventType.RedCard) Add(totals, "red", 1.0 / N);
        }
    }

    AddTeam(f.HomeName, Points(f.Score[0], f.Score[1]), hp);
    AddTeam(f.AwayName, Points(f.Score[1], f.Score[0]), ap);
    foreach (var (name, goals) in f.Scorers) Add(realGoals, name, goals);
}

Console.WriteLine("\n\n=== Per match: real vs engine ===");
Console.WriteLine($"{"goals",-8} {fx.Average(f => f.Score[0] + f.Score[1]),6:F2} {totals["goals"] / fx.Count,6:F2}");
foreach (var key in new[] { "shots", "sot", "corners", "fouls", "yellow", "red" })
    Console.WriteLine($"{key,-8} {fx.Average(f => f.Real[key]),6:F2} {totals[key] / fx.Count,6:F2}");

Console.WriteLine("\n=== Points: second half of the season ===");
Console.WriteLine($"{"Team",-24} {"Games",5} {"Real",5} {"Engine",7}");
foreach (var (team, t) in table.OrderByDescending(x => x.Value.Real))
    Console.WriteLine($"{team,-24} {t.Games,5} {t.Real,5:F0} {t.Sim,7:F1}");

Console.WriteLine("\n=== Top scorers: real vs engine ===");
foreach (var (name, goals) in realGoals.OrderByDescending(x => x.Value).Take(10))
    Console.WriteLine($"{name,-40} {goals,3} {simGoals.GetValueOrDefault(name),6:F1}");

// قصة ماتش واحد: غيّر الرقمين دول
ShowMatch(index: 0, seed: 7);

void ShowMatch(int index, int seed)
{
    var f = fx[index];
    var r = sim.Simulate(new MatchInput(seed, f.Home, f.Away));
    string Name(int? id) => id is { } x ? f.Names.GetValueOrDefault(x.ToString(), x.ToString()) : "";

    Console.WriteLine($"\n=== {f.HomeName} {r.Score.Home} - {r.Score.Away} {f.AwayName} (real {f.Score[0]} - {f.Score[1]}) ===");
    foreach (var e in r.Events.Where(e => e.Type is not (MatchEventType.Foul or MatchEventType.Corner
        or MatchEventType.Tackle or MatchEventType.Interception or MatchEventType.ShotMissed)))
    {
        var who = e.Type == MatchEventType.Substitution ? $"{Name(e.InId)} for {Name(e.OutId)}" : Name(e.PlayerId);
        var assist = e.AssistId is null ? "" : $" (assist: {Name(e.AssistId)})";
        var minute = e.Minute > 90 ? $"90+{e.Minute - 90}" : e.Minute.ToString();
        Console.WriteLine($"{minute,4}' {(e.Team == TeamSide.Home ? f.HomeName : f.AwayName),-20} {e.Type,-13} {who}{assist}");
    }

    Console.WriteLine($"\nShape: {r.HomeShape} vs {r.AwayShape} | Added time: {r.AddedMinutes} | Possession: {r.Possession.Home}% - {r.Possession.Away}%");
    foreach (var side in new[] { TeamSide.Home, TeamSide.Away })
    {
        Console.WriteLine($"\n{(side == TeamSide.Home ? f.HomeName : f.AwayName),-40} Ability  Form  Rating");
        foreach (var p in r.Players.Where(p => p.Team == side).OrderByDescending(p => p.MatchRating))
            Console.WriteLine($"{Name(p.PlayerId),-40} {p.Ability,7} {p.Form,5:+0.0;-0.0;0} {p.MatchRating,7:F1}");
    }
}

void AddTeam(string name, int real, double simulated)
{
    var t = table.GetValueOrDefault(name);
    table[name] = (t.Games + 1, t.Real + real, t.Sim + simulated);
}

static int Points(int own, int other) => own > other ? 3 : own == other ? 1 : 0;

record Fixture(string Date, string HomeName, string AwayName, Dictionary<string, string> Names,
    Dictionary<string, int> Scorers, Dictionary<string, int> Real, TeamInput Home, TeamInput Away, int[] Score);
