using System.Text.Json;
using FootballMatchEngine;
var fx = JsonSerializer.Deserialize<List<Fixture>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures.json")))!;
var sim = new MatchSimulator();
const int N = 300;
var count = new Dictionary<string, double>();
void Add(string k, double v) => count[k] = count.GetValueOrDefault(k) + v;
double brier = 0, baseline = 0; int hit = 0, rejected = 0, used = 0;
int hw = fx.Count(f => f.Score[0] > f.Score[1]), dr = fx.Count(f => f.Score[0] == f.Score[1]);
double[] baseP = [(double)hw / fx.Count, (double)dr / fx.Count, (double)(fx.Count - hw - dr) / fx.Count];
foreach (var f in fx)
{
    var p = new double[3];
    try
    {
        for (var s = 1; s <= N; s++)
        {
            var r = sim.Simulate(new MatchInput(s, f.Home, f.Away));
            p[(int)r.Result] += 1.0 / N;
            Add("HG", r.Score.Home); Add("AG", r.Score.Away);
            foreach (var e in r.Events) Add(e.Type.ToString(), 1);
        }
    }
    catch (ArgumentException) { rejected++; continue; }
    used++;
    var actual = f.Score[0] > f.Score[1] ? 0 : f.Score[0] == f.Score[1] ? 1 : 2;
    for (var i = 0; i < 3; i++)
    {
        brier += Math.Pow(p[i] - (i == actual ? 1 : 0), 2);
        baseline += Math.Pow(baseP[i] - (i == actual ? 1 : 0), 2);
    }
    if (p[actual] >= p.Max()) hit++;
}
foreach (var (k, v) in count) Console.WriteLine($"{k} {v / (N * used):F3}");
Console.WriteLine($"used {used} rejected {rejected} | brier {brier / used:F3} baseline {baseline / used:F3} | favourite correct {100.0 * hit / used:F1}%");
record Fixture(TeamInput Home, TeamInput Away, int[] Score);
