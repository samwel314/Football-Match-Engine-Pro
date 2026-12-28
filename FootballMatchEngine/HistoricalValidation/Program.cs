using System.Globalization;
using System.Text.Json;
using FootballMatchEngine;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: dotnet run -- <StatsBomb-open-data-repo-root> [simulations-per-match]");
    return 2;
}

var dataRoot = Path.GetFullPath(args[0]);
var simulationsPerMatch = args.Length == 2 && int.TryParse(args[1], out var parsed) ? parsed : 250;
if (simulationsPerMatch < 1)
{
    Console.Error.WriteLine("simulations-per-match must be at least 1.");
    return 2;
}

var matchesPath = Path.Combine(dataRoot, "data", "matches", "43", "106.json");
if (!File.Exists(matchesPath))
{
    Console.Error.WriteLine($"Missing {matchesPath}. Download StatsBomb Open Data and pass its repository root.");
    return 2;
}

var matches = LoadMatches(matchesPath)
    .Where(m => m.Stage == "Group Stage")
    .OrderBy(m => m.Date)
    .ThenBy(m => m.Id)
    .ToArray();
var simulator = new MatchSimulator();
var history = new Dictionary<int, PlayerHistory>();
var evaluated = new List<Evaluation>();
var skipped = 0;
var neutralTactics = new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed);

foreach (var matchDate in matches.GroupBy(m => m.Date).OrderBy(g => g.Key))
{
    var historyToAdd = new List<List<JsonElement>>();
    foreach (var match in matchDate)
    {
        var eventsPath = Path.Combine(dataRoot, "data", "events", $"{match.Id}.json");
        var lineupsPath = Path.Combine(dataRoot, "data", "lineups", $"{match.Id}.json");
        if (!File.Exists(eventsPath) || !File.Exists(lineupsPath))
        {
            skipped++;
            continue;
        }

        var events = LoadEvents(eventsPath);
        var teams = LoadLineups(lineupsPath, history);
        historyToAdd.Add(events);
        if (!teams.TryGetValue(match.HomeId, out var home) || !teams.TryGetValue(match.AwayId, out var away)
            || home.Players.Count != 11 || away.Players.Count != 11)
        {
            skipped++;
            continue;
        }

        var input = new MatchInput(
            Seed: match.Id,
            Home: new TeamInput("StatsBomb lineup", neutralTactics, home.Players, home.Bench, []),
            Away: new TeamInput("StatsBomb lineup", neutralTactics, away.Players, away.Bench, []));

        var homeWins = 0;
        var draws = 0;
        var awayWins = 0;
        var expectedHomeGoals = 0.0;
        var expectedAwayGoals = 0.0;
        for (var seed = 0; seed < simulationsPerMatch; seed++)
        {
            var output = simulator.Simulate(input with { Seed = ((long)match.Id << 32) ^ (uint)seed });
            expectedHomeGoals += output.Score.Home;
            expectedAwayGoals += output.Score.Away;
            switch (output.Result)
            {
                case MatchResultKind.HomeWin: homeWins++; break;
                case MatchResultKind.Draw: draws++; break;
                case MatchResultKind.AwayWin: awayWins++; break;
            }
        }

        var pHome = homeWins / (double)simulationsPerMatch;
        var pDraw = draws / (double)simulationsPerMatch;
        var pAway = awayWins / (double)simulationsPerMatch;
        var actual = match.HomeScore > match.AwayScore ? MatchResultKind.HomeWin
            : match.HomeScore < match.AwayScore ? MatchResultKind.AwayWin : MatchResultKind.Draw;
        var actualProbability = actual switch
        {
            MatchResultKind.HomeWin => pHome,
            MatchResultKind.Draw => pDraw,
            _ => pAway
        };
        evaluated.Add(new Evaluation(match, pHome, pDraw, pAway,
            expectedHomeGoals / simulationsPerMatch, expectedAwayGoals / simulationsPerMatch,
            actual, Math.Max(actualProbability, 1.0 / (simulationsPerMatch + 1))));
    }

    // Add the day's matches only after all matches that day have been simulated.
    foreach (var events in historyToAdd) UpdateHistory(events, history);
}

if (evaluated.Count == 0)
{
    Console.Error.WriteLine("No eligible matches found. Check that the matching events and lineups files are present.");
    return 2;
}

var correct = evaluated.Count(e => e.Predicted == e.Actual);
var logLoss = evaluated.Average(e => -Math.Log(e.ActualProbability));
var homeMae = evaluated.Average(e => Math.Abs(e.ExpectedHomeGoals - e.Match.HomeScore));
var awayMae = evaluated.Average(e => Math.Abs(e.ExpectedAwayGoals - e.Match.AwayScore));
Console.WriteLine($"StatsBomb FIFA World Cup 2022 group stage: {evaluated.Count} matches evaluated, {skipped} skipped; {simulationsPerMatch} simulations each.");
Console.WriteLine($"Outcome accuracy: {correct}/{evaluated.Count} ({correct * 100.0 / evaluated.Count:F1}%)");
Console.WriteLine($"Multiclass log loss: {logLoss:F3} (lower is better)");
Console.WriteLine($"Expected-goal MAE: home {homeMae:F2}, away {awayMae:F2}");
Console.WriteLine();
Console.WriteLine("Date       Match                               Actual  P(H)   P(D)   P(A)   Expected goals");
foreach (var item in evaluated)
{
    Console.WriteLine($"{item.Match.Date:yyyy-MM-dd} {item.Match.HomeName,-18} vs {item.Match.AwayName,-18} " +
        $"{item.Match.HomeScore}-{item.Match.AwayScore,-3} {item.HomeProbability,5:P0} {item.DrawProbability,6:P0} {item.AwayProbability,6:P0} " +
        $"{item.ExpectedHomeGoals:F2}-{item.ExpectedAwayGoals:F2}");
}

return 0;

static IEnumerable<HistoricalMatch> LoadMatches(string path)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    foreach (var item in doc.RootElement.EnumerateArray())
    {
        yield return new HistoricalMatch(
            item.GetProperty("match_id").GetInt32(),
            DateOnly.Parse(item.GetProperty("match_date").GetString()!, CultureInfo.InvariantCulture),
            item.GetProperty("home_team").GetProperty("home_team_id").GetInt32(),
            item.GetProperty("away_team").GetProperty("away_team_id").GetInt32(),
            item.GetProperty("home_team").GetProperty("home_team_name").GetString()!,
            item.GetProperty("away_team").GetProperty("away_team_name").GetString()!,
            item.GetProperty("home_score").GetInt32(),
            item.GetProperty("away_score").GetInt32(),
            item.GetProperty("competition_stage").GetProperty("name").GetString()!);
    }
}

static Dictionary<int, TeamLineup> LoadLineups(string path, Dictionary<int, PlayerHistory> history)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    var result = new Dictionary<int, TeamLineup>();
    foreach (var team in doc.RootElement.EnumerateArray())
    {
        var teamId = team.GetProperty("team_id").GetInt32();
        var starters = new List<PlayerInput>();
        var bench = new List<BenchPlayerInput>();
        foreach (var player in team.GetProperty("lineup").EnumerateArray())
        {
            var playerId = player.GetProperty("player").GetProperty("id").GetInt32();
            var positions = player.GetProperty("positions").EnumerateArray().ToArray();
            var startingPosition = positions.FirstOrDefault(p =>
                p.TryGetProperty("start_reason", out var reason) && reason.GetString() == "Starting XI");
            if (startingPosition.ValueKind == JsonValueKind.Object)
            {
                var position = MapPosition(startingPosition.GetProperty("position").GetString());
                starters.Add(new PlayerInput(playerId, position, position, history.GetValueOrDefault(playerId)?.ToStats()));
            }
            else
            {
                var naturalPosition = positions.Length == 0 ? "CM" : MapPosition(positions[0].GetProperty("position").GetString());
                bench.Add(new BenchPlayerInput(playerId, naturalPosition, history.GetValueOrDefault(playerId)?.ToStats()));
            }
        }
        result[teamId] = new TeamLineup(starters, bench);
    }
    return result;
}

static List<JsonElement> LoadEvents(string path)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(path));
    return doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
}

static void UpdateHistory(IEnumerable<JsonElement> events, Dictionary<int, PlayerHistory> history)
{
    var perMatch = new Dictionary<int, PlayerHistory>();
    foreach (var item in events)
    {
        if (!item.TryGetProperty("player", out var player) || player.ValueKind != JsonValueKind.Object
            || !player.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.Number) continue;
        var id = idElement.GetInt32();
        if (!perMatch.TryGetValue(id, out var stats)) perMatch[id] = stats = new PlayerHistory();
        var type = GetName(item, "type");
        switch (type)
        {
            case "Shot":
                stats.Shots++;
                if (GetName(item, "shot", "outcome") == "Goal") stats.Goals++;
                break;
            case "Pass":
                stats.Passes++;
                if (!item.GetProperty("pass").TryGetProperty("outcome", out _)) stats.AccuratePasses++;
                break;
            case "Foul Committed": stats.Fouls++; break;
            case "Duel":
                if (GetName(item, "duel", "type") == "Tackle") stats.Tackles++;
                break;
            case "Goal Keeper":
                if (GetName(item, "goalkeeper", "type") == "Shot Faced" && GetName(item, "goalkeeper", "outcome").StartsWith("Saved", StringComparison.Ordinal)) stats.Saves++;
                break;
        }
    }

    foreach (var item in events)
    {
        var type = GetName(item, "type");
        if (type != "Starting XI" && type != "Substitution") continue;
        if (!item.TryGetProperty("team", out var team) || !team.TryGetProperty("id", out var teamIdElement)) continue;
        var teamId = teamIdElement.GetInt32();
        if (!item.TryGetProperty("tactics", out var tactics) || !tactics.TryGetProperty("lineup", out var lineup)) continue;
        foreach (var player in lineup.EnumerateArray())
        {
            if (!player.TryGetProperty("player", out var p) || !p.TryGetProperty("id", out var idElement)) continue;
            var id = idElement.GetInt32();
            if (!perMatch.TryGetValue(id, out var stats)) perMatch[id] = stats = new PlayerHistory();
            stats.Minutes = Math.Max(stats.Minutes, 45); // Minimum for a listed match appearance; event duration may be unavailable.
        }
    }

    foreach (var (id, matchStats) in perMatch)
    {
        if (!history.TryGetValue(id, out var cumulative)) history[id] = cumulative = new PlayerHistory();
        cumulative.Add(matchStats);
    }
}

static string GetName(JsonElement element, params string[] path)
{
    var current = element;
    foreach (var property in path)
    {
        if (!current.TryGetProperty(property, out current)) return "";
    }
    return current.ValueKind == JsonValueKind.Object && current.TryGetProperty("name", out var name)
        ? name.GetString() ?? ""
        : current.ValueKind == JsonValueKind.String ? current.GetString() ?? "" : "";
}

static string MapPosition(string? value) => value switch
{
    "Goalkeeper" => "GK",
    "Center Back" or "Left Center Back" or "Right Center Back" => "CB",
    "Left Back" => "LB", "Right Back" => "RB",
    "Left Wing Back" => "LWB", "Right Wing Back" => "RWB",
    "Defensive Midfield" => "CDM", "Center Midfield" => "CM",
    "Attacking Midfield" => "CAM", "Left Midfield" => "LM", "Right Midfield" => "RM",
    "Left Wing" => "LW", "Right Wing" => "RW",
    "Center Forward" or "Striker" => "ST",
    _ => "CM"
};

sealed record HistoricalMatch(int Id, DateOnly Date, int HomeId, int AwayId, string HomeName, string AwayName, int HomeScore, int AwayScore, string Stage);
sealed record TeamLineup(List<PlayerInput> Players, List<BenchPlayerInput> Bench);
sealed record Evaluation(HistoricalMatch Match, double HomeProbability, double DrawProbability, double AwayProbability,
    double ExpectedHomeGoals, double ExpectedAwayGoals, MatchResultKind Actual, double ActualProbability)
{
    public MatchResultKind Predicted => HomeProbability >= DrawProbability && HomeProbability >= AwayProbability ? MatchResultKind.HomeWin
        : DrawProbability >= AwayProbability ? MatchResultKind.Draw : MatchResultKind.AwayWin;
}

sealed class PlayerHistory
{
    public double Minutes { get; set; }
    public double Goals { get; set; }
    public double Shots { get; set; }
    public double Tackles { get; set; }
    public double Fouls { get; set; }
    public double Saves { get; set; }
    public double Passes { get; set; }
    public double AccuratePasses { get; set; }
    public PlayerStats ToStats() => new()
    {
        Minutes = Minutes,
        Goals = Goals,
        ShotsTotal = Shots,
        Tackles = Tackles,
        Fouls = Fouls,
        Saves = Saves,
        AccuratePassesPct = Passes == 0 ? null : AccuratePasses * 100 / Passes
    };
    public void Add(PlayerHistory other)
    {
        Minutes += other.Minutes;
        Goals += other.Goals;
        Shots += other.Shots;
        Tackles += other.Tackles;
        Fouls += other.Fouls;
        Saves += other.Saves;
        Passes += other.Passes;
        AccuratePasses += other.AccuratePasses;
    }
}
