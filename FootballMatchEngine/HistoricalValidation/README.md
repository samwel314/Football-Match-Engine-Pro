# Historical match validation

This is a separate offline console app. It does not change the normal demo's `Program.cs` and does not add HTTP to the match engine.

## Data

Use StatsBomb Open Data, FIFA World Cup 2022 (`competition_id=43`, `season_id=106`). Download the repository from [StatsBomb Open Data](https://github.com/hudl/open-data), then pass the repository root (the folder containing `data`) to this app. Required files are:

- `data/matches/43/106.json`
- `data/events/{match_id}.json`
- `data/lineups/{match_id}.json`

The runner uses group-stage fixtures with available lineups and event files. It uses the actual starting XI and historical player statistics accumulated only from earlier matches in this dataset. It does not use current-match events as player ratings, and it does not feed actual substitutions into the simulation. Tactics are neutral because this dataset does not provide a reliable pre-match tactic field.

StatsBomb requests attribution when sharing research or analysis based on its data. No StatsBomb data files are copied into this repository.

## Run

```powershell
dotnet run --project .\HistoricalValidation\FootballMatchEngine.HistoricalValidation.csproj -- "D:\data\open-data" 250
```

The second argument is the number of seeded simulations per historical match. Output includes multiclass outcome accuracy, log loss, and mean absolute error for expected home and away goals. This is a probabilistic evaluation: one seed is not treated as a prediction benchmark.
