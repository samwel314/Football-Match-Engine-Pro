using System.Text.Json;
using FootballMatchEngine;

internal static class Program
{
    private const int Matches = 10_000;

    private static void Main()
    {
        var attacking = CreateTeam(1, "4-3-3", Mentality.Attacking, Pressing.High, PassingStyle.Short);
        var defensive = CreateTeam(21, "5-4-1", Mentality.Defensive, Pressing.Low, PassingStyle.Long);
        Run("Attacking 4-3-3 vs Defensive 5-4-1", attacking, defensive);

        // نفس الخطة، والفرق في مستوى اللاعبين بس
        var strong = CreateTeam(1, "4-3-3", Mentality.Attacking, Pressing.High, PassingStyle.Short, strong: true);
        var weak = CreateTeam(21, "4-3-3", Mentality.Attacking, Pressing.High, PassingStyle.Short);
        Run("Strong vs Weak", strong, weak);
    }

    private static void Run(string title, TeamInput home, TeamInput away)
    {
        var simulator = new MatchSimulator();
        var positions = home.Players.Concat(away.Players)
            .ToDictionary(p => p.Id, p => p.Position);

        int homeWins = 0, awayWins = 0, draws = 0, totalGoals = 0;
        double possession = 0;
        var scorers = new Dictionary<string, int>();
        var eventCounts = new Dictionary<string, int>();

        for (var seed = 1; seed <= Matches; seed++)
        {
            var r = simulator.Simulate(new MatchInput(seed, home, away));

            if (r.Score.Home > r.Score.Away) homeWins++;
            else if (r.Score.Home < r.Score.Away) awayWins++;
            else draws++;

            totalGoals += r.Score.Home + r.Score.Away;
            possession += r.Possession.Home;

            foreach (var e in r.Events)
            {
                var type = e.Type.ToString();
                eventCounts[type] = eventCounts.GetValueOrDefault(type) + 1;

                if (type is "Goal" or "PenaltyGoal")
                {
                    var position = positions[Convert.ToInt32(e.PlayerId)];
                    scorers[position] = scorers.GetValueOrDefault(position) + 1;
                }
            }
        }

        var first = simulator.Simulate(new MatchInput(12345, home, away));
        var second = simulator.Simulate(new MatchInput(12345, home, away));
        var deterministic = JsonSerializer.Serialize(first) == JsonSerializer.Serialize(second);

        Console.WriteLine($"\n=== {title} ===");
        Console.WriteLine($"Home {homeWins * 100.0 / Matches:F1}% | Draw {draws * 100.0 / Matches:F1}% | Away {awayWins * 100.0 / Matches:F1}%");
        Console.WriteLine($"Avg goals: {(double)totalGoals / Matches:F2} | Home possession: {possession / Matches:F1}%");
        Console.WriteLine($"Deterministic: {deterministic}");

        Console.WriteLine("Events per match:");
        foreach (var (type, count) in eventCounts)
            Console.WriteLine($"  {type}: {(double)count / Matches:F2}");

        Console.WriteLine("Goals by position:");
        foreach (var (position, count) in scorers.OrderByDescending(x => x.Value))
            Console.WriteLine($"  {position}: {count * 100.0 / totalGoals:F1}%");
    }

    private static TeamInput CreateTeam(
        int firstId, string formation, Mentality mentality,
        Pressing pressing, PassingStyle passing, bool strong = false)
    {
        string[] positions = formation == "5-4-1"
            ? ["GK", "LWB", "CB", "CB", "CB", "RWB", "LM", "CM", "CM", "RM", "ST"]
            : ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];

        var players = positions
            .Select((position, index) => new PlayerInput(
                Id: firstId + index,
                Position: position,
                NaturalPosition: position,
                Stats: new PlayerStats
                {
                    Minutes = 1800,
                    Rating = strong ? 7.6 : 6.9,
                    Goals = position == "GK" ? 0 : position == "ST" ? (strong ? 18 : 10) : 2,
                    ShotsTotal = position == "GK" ? 0 : position == "ST" ? (strong ? 80 : 55) : 25,
                    Saves = position == "GK" ? (strong ? 80 : 60) : null,
                    AccuratePassesPct = strong ? 86 : 76
                }))
            .ToArray();

        return new TeamInput(
            Formation: formation,
            Tactics: new TacticsInput(mentality, pressing, passing),
            Players: players,
            Bench: Array.Empty<BenchPlayerInput>(),
            Substitutions: Array.Empty<SubstitutionInput>());
    }
}