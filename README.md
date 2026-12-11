# Transformer Monitor

## Tests

The backend tests need the .NET 10 SDK and a running Docker. They start a PostgreSQL 18 container of their own with
[Testcontainers](https://dotnet.testcontainers.org/), so they need no database set up and leave the one from
`docker compose` alone.

```sh
cd backend
dotnet test
```

The first run pulls the `postgres:18` image. Each test gets a database of its own, copied from a template that the
migrations build once per run, so the tests run in parallel without seeing each other's data.

To run some of them, filter by name:

```sh
dotnet test --project tests/TransformerMonitor.Tests --filter-method "*Two_closes_at_once*"
```

`backend/global.json` makes `dotnet test` run in its Microsoft.Testing.Platform mode: with the .NET 10 SDK,
xUnit v3 4.x does not run in the older VSTest mode.

What the tests in `backend/tests/TransformerMonitor.Tests/Data` check:

- **Migrations.** They build the whole schema on an empty database, and the model has no change that lacks a
  migration.
- **`voltage_days`.** The day sum, minimum, maximum and count follow the 24 hourly readings, also when an hour is
  missing and is filled later. The table refuses a day without readings, with other hours than 0–23, for an unknown
  transformer or outside the months that exist. Through EF, `Voltages[h]` is the reading at hour h.
- **Creating months.** Each month from `OldestMonth` to `MonthsAhead` months ahead is created once and holds its own
  days, and a new month in UTC adds one month at the end. `MissingMonths`, which the health check reports, finds a
  month that the daily run should have created.
- **Closing months.** A month with data is closed `CloseAfterDays` after it ends, and only once. The current month
  and the months ahead stay open. The day and hour charts read a closed month from its indexes alone.
- **When a run goes wrong.** A run that waits too long for a lock, or is stopped during VACUUM, leaves nothing half
  done, and the next run finishes the work. Two runs at once create each month and build each index once.
- **Options.** An invalid partition option stops the application when it starts.
