# Design

## Architecture

The backend is five .NET 10 projects. `Data` holds the schema, the migrations and the partition logic. The rest are programs that reference only `Data`:

- `Migrator` applies the migrations.
- `PartitionMaintenance` creates months ahead and closes ended ones. In production it runs daily from cron.
- `Importer` imports the files and exits.
- `Api` serves the frontend.

The importer runs no DDL, so it needs only write rights on the data.

## Database

**One row per transformer and UTC day.** `voltage_days.voltages` is a `real[]` of that day's 24 hourly voltages: position 1 is 00:00 UTC, position 24 is 23:00, and NULL means no reading for that hour. The sample's 719,734 readings become 29,874 rows. Each row also stores the day's sum, minimum, maximum and count as generated columns, so a day chart reads them without unpacking the array. A reading that arrives later fills its position in the existing row.

- Against a row per reading: for 10,000 transformers, one hour of readings wrote 7.8 MB of WAL instead of 63.5 MB.
- The cost: a new hour rewrites the day's row. Fillfactor 85 keeps 80% of these updates HOT.

**Monthly partitions.** `voltage_days` is split into one table per calendar month (UTC), e.g. `voltage_days_2026_08`. The migrations create only the parent table. The months come from `PartitionMaintenance`:

- `create` makes the months from `Partitions:OldestMonth` to 3 months ahead. In compose it runs before the import; in production it runs daily, so the month a reading needs always exists. A reading for a missing month fails the import loudly, and the health check reports the missing month before that happens.
- `close` closes a month 2 days after it ends. It vacuums the month and builds two indexes with `INCLUDE` (the day values, and the array), so the charts read a closed month with index-only scans. An open month has only its primary key, which keeps the hourly writes cheap.
- For 10 transformers, pages read for an hour chart over 1,500 hours / a day chart over 1 year / over 4 years: 249 / 426 / 1,173 with these indexes, 690 / 3,910 / 15,410 with the primary key only.
- Yearly partitions were rejected: the open year's primary key made daily ingestion write 2–2.5× the WAL.

**`transformers`:** `id` is the `assetId`. `name`, `region` and `health` may be NULL, because only the `assetId` is required. `health` is a smallint from 1 (Critical) to 5 (Excellent).

## Import

- The file is streamed item by item. Whole items are collected into batches of up to 5,000 rows, and each batch is one transaction: COPY into temporary tables, then one upsert that only fills empty hours and, through `RETURNING old` (PostgreSQL 18), finds the hours where the database already had another value.
- An hourly file of 100,000 transformers took 2.4–2.5 s on 2 CPU / 4 GB, against 34.6 s row by row in one transaction. The sample takes about 3 s.
- No duplicates: a file is known by its SHA-256, and an hour is never written twice. The first value of an hour stays; a later, different one is set aside in `import_conflicts`, because the task does not say the last one wins.
- `import_files.items_done` is updated in each batch's transaction, so a stopped import goes on where it stopped. An advisory lock lets only one import run at a time.
- `ANALYZE transformers` runs each time the table has doubled. Without it, the foreign-key checks of a first import kept a plan made for an empty table: 10 ms in one run, 527 ms in another, for 4,980 checks.
- Each problem has a reason code, and a map in code gives the resolver that handles it. The resolver's name is stored with every record, so old records stay readable if the handling changes.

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

Each is recorded with the value from the file (see README, Import). Kept as they are: 50 voltages with a decimal (stored as `real`), missing hours in 17 transformers (the chart line breaks instead of dropping to zero), and 488 readings more than 20% from their transformer's median. The importer also checks for problems the sample does not have, such as a missing `assetId`, a timestamp not on the hour, in the future or without a zone, and a negative voltage; `ImportIssueReason.cs` lists them all.

## At 100,000 transformers and several years

- `voltage_days` gets 100,000 rows a day, 36.5 million a year, in one partition per month. Old months can be detached or dropped whole.
- Hourly ingestion: one file took 2.4–2.5 s and writes about 1.9–2.1 GB of WAL a day (measured on 2,000 transformers and scaled by 50).
- Closing a month of 100,000 transformers took 0.9–1.4 s and 1.6–3.8 s for the two indexes and 1.5–1.8 s for the VACUUM, on 2 CPU / 4 GB.
- A year of history for 1,000 transformers (365,000 rows) took 8.0 s to import; for 100,000 that would be about 13 minutes, scaled linearly and not measured.
- The current month has no `INCLUDE` indexes, so charts over it read one table page per transformer and day.
- What would break first: the problem tables grow with every bad reading, and one connection limits the import. Both are below.

## Possible later work

- Vacuum closed months that changed after closing, so the charts again read only their indexes.
- Keep `import_issues`, `import_reading_issues` and `import_conflicts` from growing without limit: back up and delete old rows, or partition them by month and detach old months.
  - `import_reading_issues` gets a row per reading and reason, e.g. 100,000 rows for an hourly file whose sender pads every voltage (210). Grouping per item and reason would cut that, but a reading would lose its own row.
- Import over several connections, each transformer always on the same one (`assetId % N`). The hourly file of 100,000 transformers took 2.4–2.5 s with one and 1.6–1.7 s with two, on 2 CPUs.
- Skip files still being written: the sender is a third party, and Linux does not lock a file being written. Take only files unchanged for `MinFileAge`, as Apache Camel's `readLockMinAge` does. Today a half-written file fails, and the next run imports it whole.
- Add `array_ndims(voltages) = 1` to `ck_voltage_days_hours`, which checks only the first dimension.
- Normalize `name` and `region` (e.g. `lower(...)` copies) so search needs no case-insensitive collation and runs as a plain LIKE. Under the collation, the first search page for "oak" took 126 ms instead of 13 ms (100,000 transformers, 2 CPU / 4 GB).
