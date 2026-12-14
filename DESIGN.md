# Design

## Architecture

- **Backend**, .NET 10. `Data` holds the schema, the migrations and the partition logic. Four programs reference only `Data`: `Migrator` applies the migrations, `PartitionMaintenance` creates and closes months (daily from cron in production), `Importer` imports the files and exits, and `Api` serves the API.
- **Frontend**, Vue 3 with TypeScript. nginx serves the built page and passes `/api` on to the API, so the page and the API share one address.
- **Compose** runs everything in order: database, migrations, partitions, import, closing the ended months, API, page.

The importer runs no DDL, so it needs only write rights on the data.

## Main decisions

**One row per transformer and UTC day.** `voltage_days.voltages` is a `real[]` of the day's 24 hourly voltages, NULL for an hour without a reading. Generated columns keep the day's sum, minimum, maximum and count, so a day chart does not unpack the array. Against a row per reading, an hour of readings for 10,000 transformers wrote 7.8 MB of WAL instead of 63.5 MB. The cost is that each new hour rewrites the day's row (fillfactor 85 keeps most of these updates HOT).

**Monthly partitions, indexed when closed.** `PartitionMaintenance create` makes the months up to 3 ahead. `close` vacuums a month 2 days after it ends and builds `INCLUDE` indexes, so charts read closed months with index-only scans, while the open month keeps only its primary key for cheap writes. A day chart of 10 transformers over 4 years reads 1,173 pages instead of 15,410. Yearly partitions were rejected: the open year's primary key doubled the WAL of daily ingestion.

**Import.** The file is streamed, and batches of up to 5,000 rows are each one transaction: COPY into temporary tables, then one upsert that only fills empty hours. A file is known by its SHA-256 and an hour is never written twice. A later, different value is kept aside as a conflict, because the task does not say the last one wins. A stopped import goes on after its last batch. An hourly file of 100,000 transformers takes about 2.5 s on 2 CPU / 4 GB.

**API.** Minimal APIs, one folder per feature. The table uses offset paging with the id as tie-breaker, and the total is computed only on request, because counting reads every matching row. Name and region use a case-insensitive collation, and the sort indexes include the other columns. The chart returns hour or day buckets in UTC. A day's average is the sum divided by the readings it has, not by 24. Every limit is an option, and a request over a limit gets a 400 that names the parameter (see README, API). `/alive` tells an orchestrator whether to restart the API, and `/health` whether to send it traffic, so a database outage takes the API out of traffic without restarting it.

**Frontend.** Vuetify for the components, TanStack Query for the server data (caching, cancelled requests, the previous page shown while the next one loads), and ECharts for the chart. The whole view (filters, sort, page, selected transformers, days, bucket) lives in the URL, so a copied link opens the same view. The API client is generated from `frontend/openapi.json`, which the Api's Debug build writes, so a changed API breaks the frontend's type check. The chart shows at most 8 lines, the number of colors that stay distinguishable, also for color-blind readers. It switches to days when hours would pass the point limit, and its line breaks where an hour has no reading.

## Data problems

Found in `sampledata.json`:

| Problem | Count | Handling |
|---|---|---|
| Voltage not a number (`N/A`, `n/a`, `ERR`, empty, null) | 185 | skip the reading |
| The same hour twice, same voltage | 1,618 | keep one |
| The same hour twice, another voltage (up to 878 V apart) | 98 | keep the first, record both values |
| Health in odd case or with spaces, e.g. `" Excellent "` | 6 | fix |
| Region null | 3 | store NULL |
| Transformer 223 twice, identical | 1 | import both; the second adds nothing |

Each is recorded with the value from the file (see README, Import). Kept as they are: 50 voltages with a decimal, missing hours in 17 transformers (the chart line breaks), and 488 readings more than 20% from their transformer's median. `ImportIssueReason.cs` lists the problems the importer also checks for, such as a missing `assetId` or a timestamp without a zone.

## At 100,000 transformers and several years

- `voltage_days` gets 36.5 million rows a year, one partition per month. Old months can be detached or dropped whole.
- Hourly ingestion stays at about 2.5 s a file. Closing a month takes a few seconds.
- Charts over the current month are slower than over closed months, because the open month has no `INCLUDE` indexes.
- What breaks first: the problem tables grow with every bad reading, and one connection limits the import (see below).

## Possible later work

- Vacuum closed months that changed after closing, so the charts again read only their indexes.
- Keep `import_issues`, `import_reading_issues` and `import_conflicts` from growing without limit, by deleting or detaching old rows by month.
- Import over several connections, each transformer always on the same one (`assetId % N`).
- Skip files still being written, by taking only files unchanged for a minimum age.
- Add `array_ndims(voltages) = 1` to `ck_voltage_days_hours`, which checks only the first dimension.
- Normalize `name` and `region` into lower-case columns, so search runs as a plain LIKE without the collation (the first search page took 126 ms instead of 13 ms).
- Authentication (out of scope): OpenID Connect sign-in, with the API validating bearer tokens.
- Cloud deployment (out of scope): the page from a CDN or static hosting, the API behind a load balancer with `/alive` and `/health` as its probes, `PartitionMaintenance` as a daily job.

## Use of AI tools

AI was used for information, brainstorming, consultation, measurements and code generation. The architecture and the decisions are mostly mine. I reviewed almost all of the backend code, though an optimization in the importer may have slipped past me. The frontend code is mostly AI-generated and not reviewed line by line. I made its main design decisions: the libraries, the view state in the URL, the generated API client and how the chart behaves.
