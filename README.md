# Transformer Monitor

## Run

Needs Docker. From the repository root:

```sh
docker compose up
```

This starts PostgreSQL 18 on port 5432 (database `transformers`, user and password `postgres`) and then runs four
one-shot services, each after the previous one has finished:

1. `migrator` applies the EF Core migrations.
2. `partition-maintenance` creates the monthly partitions of `voltage_days`, from `Partitions__OldestMonth`
   (default 2026-08) to 3 months ahead.
3. `importer` imports the JSON files (see Import).
4. `partition-close` closes the months that have ended: it vacuums them and builds the indexes the charts read.

`docker compose down -v` deletes the database.

## Import

The import runs once during `docker compose up`, after the partitions exist. It imports every `*.json` file in the
folder `IMPORT_FOLDER` (default `./data`, which holds `sampledata-small.json`), oldest modification time first. The
folder is mounted read-only, so the files stay where they are. To import the full sample, copy `sampledata.json`
into `data/` (git ignores it there), or point `IMPORT_FOLDER` at the folder that holds it:

```sh
IMPORT_FOLDER=/path/to/folder docker compose up
```

To import files that arrived later, without restarting the stack (with the same `IMPORT_FOLDER`):

```sh
docker compose run --rm importer
```

This runs `migrator` and `partition-maintenance` again first; both change nothing when there is nothing to do.

Importing again creates no duplicates. A file already imported is recognized by the SHA-256 of its content and
skipped. A reading for an hour that already has one is never written twice. An import that was stopped (Ctrl+C,
`docker stop`, a crash) goes on after its last written batch on the next run.

Problems in the data do not stop the import. Bad values are fixed or skipped (see DESIGN.md), and each one is
recorded with the value from the file and how it was resolved:

| Table | What it holds |
|---|---|
| `import_files` | one row per file: hash, start and end, error, readings added, same and conflicting |
| `import_issues` | problems of a transformer item (reasons 1xx) |
| `import_reading_issues` | problems of a reading (2xx), with its time |
| `import_conflicts` | an hour with two different voltages: the kept and the rejected value |

The reasons are listed in `backend/src/TransformerMonitor.Data/Entities/ImportIssueReason.cs`. At the end the
importer logs a summary per file and reason. The same summary from the database:

```sql
SELECT reason, resolution, count(*) FROM import_reading_issues WHERE import_file_id = 1 GROUP BY 1, 2;
```

Settings, as environment variables:

| Variable | Default | Meaning |
|---|---|---|
| `Import__SourceFolder` | `/import` in compose, where `IMPORT_FOLDER` is mounted | folder the files are read from |
| `Import__ProcessedFolder` | empty | if set, imported files are moved there |
| `Import__BatchRows` | 5,000 (100–10,000) | rows written per transaction |
| `Partitions__OldestMonth` | 2026-08-01 | readings before it are refused and reported |

Exit codes: 0 every file imported (or another import was already running), 1 a file failed, 2 wrong command line.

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
