# Transformer Monitor

Imports transformers and their hourly voltage readings from JSON files into PostgreSQL, serves them through an API,
and shows them in the browser as a table and a line chart. Design and trade-offs: [DESIGN.md](DESIGN.md).

## Run

Needs Docker. From the repository root:

```sh
docker compose up
```

This starts PostgreSQL 18 on port 5432 (database `transformers`, user and password `postgres`), then runs these
services, each after the previous one has finished:

1. `migrator` applies the EF Core migrations.
2. `partition-maintenance` creates the monthly partitions of `voltage_days`, from `Partitions__OldestMonth`
   (default 2026-08) to 3 months ahead.
3. `importer` imports the JSON files (see Import).
4. `partition-close` closes the months that have ended: it vacuums them and builds the indexes the charts read.
5. `api` serves the API on http://localhost:8080.
6. `frontend` serves the page on http://localhost:8081 with nginx, and passes `/api` on to `api`.

When the import is done, open **http://localhost:8081**. `docker compose down -v` deletes the database.

## Use

- **Table.** Search by name, filter by region and health, sort by a column, page through. Every change asks the
  API.
- **Chart.** Tick up to 8 transformers in the table to draw one line each. Pick the days with a preset (1, 7, 30,
  90 days) or the date picker. Hour shows the readings, Day the daily average; hours that would be over the point
  limit switch to days. Days and times are UTC.
- **Follow new readings** keeps the number of days and moves with the newest reading; off, the link keeps the days
  shown.
- **Link.** The whole view is in the URL: copy it to share exactly what you see.

## API

The OpenAPI description is at http://localhost:8080/openapi/v1.json.

| Endpoint | What it returns |
|---|---|
| `GET /api/transformers` | a page of transformers: `search`, `region` and `health` (repeatable), `sort` (Name, Region, Health), `direction`, `page`, `pageSize`, `includeTotal` |
| `GET /api/voltage` | one series per transformer: `ids` (repeatable), `from` (inclusive), `to` (left out), `bucket` (Hour or Day); each point has the average, minimum, maximum and count |
| `GET /api/meta` | the regions, the first and last reading, and the limits |
| `GET /alive` | 200 while the API process answers (liveness) |
| `GET /health` | 503 while the database cannot be reached (readiness); a missing partition month shows as Degraded with 200 |

Limits, as environment variables. A request over a limit gets a 400 that names the parameter:

| Variable | Default | Meaning |
|---|---|---|
| `Limits__MaxPageSize` | 100 | rows per page |
| `Limits__DefaultPageSize` | 25 | rows per page when the request gives none |
| `Limits__MaxTransformers` | 10 | transformers per chart request (the page draws at most 8) |
| `Limits__MaxPointsPerLine` | 1,500 | buckets per line, e.g. 62 days of hours |

## Import

The import runs once during `docker compose up`, after the partitions exist. It imports every `*.json` file in the
folder `IMPORT_FOLDER` (default `./data`, which holds `sampledata-small.json`), oldest modification time first. The
folder is mounted read-only. To import the full sample, copy `sampledata.json` into `data/` (git ignores it there),
or point `IMPORT_FOLDER` at its folder:

```sh
IMPORT_FOLDER=/path/to/folder docker compose up
```

To import files that arrived later without restarting the stack:

```sh
docker compose run --rm importer
```

Importing again creates no duplicates. A file already imported is recognized by the SHA-256 of its content and
skipped, and an hour is never written twice. An import that was stopped goes on after its last written batch.

Problems in the data do not stop the import. Bad values are fixed or skipped (see DESIGN.md), and each is recorded
with the value from the file and how it was handled:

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

## Development

With the stack from `docker compose up` running, the frontend dev server reloads on every change and passes `/api`
on to the API on port 8080:

```sh
cd frontend
npm install
npm run dev
```

A Debug build of the Api writes `frontend/openapi.json`, from which `npm run dev`, `build` and `test:unit` generate
the API client first.

## Tests

**Backend** (needs the .NET 10 SDK and a running Docker). The tests start a PostgreSQL 18 container of their own with
[Testcontainers](https://dotnet.testcontainers.org/) and leave the compose database alone:

```sh
cd backend
dotnet test
```

- **Data:** the migrations, the day row's sum, minimum, maximum and count, creating and closing months, runs that
  fail halfway or run at the same time, and invalid options.
- **Importer:** no duplicates on a second import, each bad record skipped or fixed and reported, readings at their
  UTC hour.
- **Api (over HTTP):** search and filters, paging with equal sort values, the hour and day charts, and a 400 one
  step over each limit.

**Frontend** (needs Node.js 22.18 or 24.12+, no backend: MSW answers in place of the API):

```sh
cd frontend
npm install
npm run test:unit
```

- A link sends the API exactly the view it holds, for the table and the chart.
- A 400 shows its message at once, after one request.
- The chart line breaks where an hour has no reading.
