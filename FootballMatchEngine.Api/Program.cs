using System.Text.Json.Serialization;
using FootballMatchEngine;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton(new MatchSimulator()); // stateless, so singleton is safe
// Accept and return enums as text: "High" instead of 2
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.MapOpenApi();
app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "Match Engine"));
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

var matches = app.MapGroup("/api/matches").WithTags("Matches");

// 1) Ready-made input: copy it, edit it, and send it to /simulate
matches.MapGet("/sample", () => Sample.Match(seed: 1));

// 2) One click: simulate the sample match
matches.MapGet("/demo", (MatchSimulator simulator, long seed = 1, bool knockout = false) =>
    simulator.Simulate(Sample.Match(seed) with { Knockout = knockout }));

// 3) Simulate any match
matches.MapPost("/simulate", (MatchInput input, MatchSimulator simulator) =>
{
    try
    {
        return Results.Ok(simulator.Simulate(input));
    }
    catch (ArgumentException ex)
    {
        return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
    }
})
    .Produces<MatchOutput>()
    .ProducesProblem(StatusCodes.Status400BadRequest);

app.Run();

static class Sample
{
    public static MatchInput Match(long seed) => new(seed,
        Team(1, new TacticsInput(Mentality.Attacking, Pressing.High, PassingStyle.Short)),
        Team(101, new TacticsInput(Mentality.Balanced, Pressing.Medium, PassingStyle.Mixed)));

    private static TeamInput Team(int firstId, TacticsInput tactics)
    {
        string[] positions = ["GK", "LB", "CB", "CB", "RB", "CM", "CM", "CM", "LW", "ST", "RW"];

        static PlayerStats Stats(string position) => new()
        {
            Ability = 75,
            Minutes = 1800,
            AccuratePassesPct = 78,
            Goals = position == "GK" ? 0 : position == "ST" ? 10 : 2,
            ShotsTotal = position == "GK" ? 0 : position == "ST" ? 55 : 20
        };

        var players = positions.Select((p, i) => new PlayerInput(firstId + i, p, p, Stats(p))).ToList();
        var bench = new List<BenchPlayerInput> { new(firstId + 11, "RW", Stats("RW")) };
        var substitutions = new List<SubstitutionInput> { new(60, firstId + 10, firstId + 11) };

        return new TeamInput("4-3-3", tactics, players, bench, substitutions);
    }
}
