using System.Text.Json;
using FootballMatchEngine;

const int matchCount = 10_000;
var fixturesPath = Path.Combine(AppContext.BaseDirectory, "fixtures.json");
var fixtures = JsonSerializer.Deserialize<List<Fixture>>(File.ReadAllText(fixturesPath))
    ?? throw new InvalidOperationException("Could not read fixtures.json.");

// The synthetic IDs from the previous example do not exist in this local dataset.
// Use a recorded fixture and the player stats stored with it instead.
var fixture = fixtures.Single(f => f.Date == "2016-01-02"
    && f.HomeName == "Leicester City" && f.AwayName == "AFC Bournemouth");
var simulator = new MatchSimulator();

long homeWins = 0, draws = 0, awayWins = 0;
long totalHomeGoals = 0, totalAwayGoals = 0;
long totalFouls = 0, totalYellows = 0, totalReds = 0, totalPenalties = 0;
long totalPossessionHome = 0;

for (var seed = 1; seed <= matchCount; seed++)
{
    var result = simulator.Simulate(new MatchInput(seed, fixture.Home, fixture.Away));
    totalHomeGoals += result.Score.Home;
    totalAwayGoals += result.Score.Away;
    totalPossessionHome += result.Possession.Home;

    switch (result.Result)
    {
        case MatchResultKind.HomeWin: homeWins++; break;
        case MatchResultKind.Draw: draws++; break;
        case MatchResultKind.AwayWin: awayWins++; break;
    }

    foreach (var matchEvent in result.Events)
    {
        switch (matchEvent.Type)
        {
            case MatchEventType.Foul: totalFouls++; break;
            case MatchEventType.YellowCard: totalYellows++; break;
            case MatchEventType.RedCard: totalReds++; break;
            case MatchEventType.PenaltyGoal:
            case MatchEventType.PenaltyMissed: totalPenalties++; break;
        }
    }
}

double Average(long total) => total / (double)matchCount;
string Check(double value, double min, double max) =>
    value >= min && value <= max ? "within target" : "outside target";

Console.WriteLine($"Real fixture: {fixture.Date} | {fixture.HomeName} vs {fixture.AwayName}");
Console.WriteLine($"Recorded score: {fixture.Score[0]}-{fixture.Score[1]}");
Console.WriteLine("Player stats loaded from Console/fixtures.json (provider and time range are not documented here).");
Console.WriteLine($"Simulated {matchCount:N0} times with seeds 1..{matchCount:N0}.\n");

Console.WriteLine("RESULTS");
Console.WriteLine($"Home win: {homeWins / (double)matchCount:P1}");
Console.WriteLine($"Draw:     {draws / (double)matchCount:P1}");
Console.WriteLine($"Away win: {awayWins / (double)matchCount:P1}");
Console.WriteLine($"Avg score: {Average(totalHomeGoals):F2} - {Average(totalAwayGoals):F2} (total {Average(totalHomeGoals + totalAwayGoals):F2} goals/match)");
Console.WriteLine($"Avg home possession: {Average(totalPossessionHome):F1}%\n");

Console.WriteLine("EVENT AVERAGES PER MATCH (requested ranges)");
Print("Goals", Average(totalHomeGoals + totalAwayGoals), 2.4, 3.0);
Print("Fouls", Average(totalFouls), 20, 26);
Print("Yellow cards", Average(totalYellows), 3, 5);
Print("Penalties", Average(totalPenalties), 0.2, 0.35);
Print("Red cards", Average(totalReds), 0.05, 0.2);

void Print(string label, double value, double min, double max) =>
    Console.WriteLine($"{label,-14} {value,6:F3}  target {min:F2}-{max:F2}: {Check(value, min, max)}");

record Fixture(string Date, string HomeName, string AwayName, Dictionary<string, string> Names,
    Dictionary<string, int> Scorers, Dictionary<string, int> Real, TeamInput Home, TeamInput Away, int[] Score);
