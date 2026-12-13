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

The first run pulls the `postgres:18` image. The migrations build a template database once per run, and every
database a test uses is a copy of it, so the tests run in parallel without seeing each other's data. A Data or
Importer test gets a database of its own. An Api test class gets one for all its tests: it is filled once, when
the first test starts, and its tests only read it.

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

The tests in `backend/tests/TransformerMonitor.Tests/Importer` run the importer over a folder of JSON files, as one
run of it does. What they check:

- **No duplicates.** The same file again is skipped. A changed file adds only its new hours: an hour that already
  has a reading keeps it, and the other voltage is recorded as a conflict. Each file counts its readings as added,
  the same or conflicting.
- **Bad records.** One of each problem found in the sample data: a voltage that is not a number, an hour twice with
  the same voltage and with another one, health with spaces, a missing region and a transformer twice. Spaces
  around a name and two spaces inside a region are fixed too. Each record is skipped or fixed as
  `DESIGN.md` (Data problems) describes, and reported with the value from the file and how it was handled.
- **UTC hours.** A reading lands at its UTC day and hour, also one with an offset such as `+02:00`.

The tests in `backend/tests/TransformerMonitor.Tests/Api` send HTTP requests to the Api, which
`WebApplicationFactory` runs in memory over a database with rows written for each case. What they check:

- **Search and filters.** The search ignores case, and `_` in it matches only itself. The region and health filters
  narrow the search, and the total counts what they leave.
- **Paging.** Rows with the same value in the sort column are ordered by id, so each row is on exactly one page.
- **Hour chart.** The points are the hours with a reading from `from` up to `to`, which is left out, also across
  midnight. An hour without a reading has no point. There is a series for each id that is a transformer, in the
  order of the request.
- **Day chart.** The points end on the day before `to`, and the average of a day divides by its number of readings.
- **Limits.** A request one step over a limit (page size, transformers, time range) gets a 400 that names the
  parameter.
