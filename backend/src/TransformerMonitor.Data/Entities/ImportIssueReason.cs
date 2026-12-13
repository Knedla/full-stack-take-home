namespace TransformerMonitor.Data.Entities;

// Why the importer skipped or fixed something. Stored as smallint and grouped by hundreds, like HTTP status
// codes: add new reasons at the end of their group, never renumber. After each reason: what the Value of its
// record holds.
public enum ImportIssueReason : short
{
    // 1xx: the transformer item (import_issues)
    MalformedItem = 100,            // not a JSON object. Value: the item
    InvalidAssetId = 101,           // missing or not an integer. Value: assetId
    InvalidName = 102,              // missing or empty. Value: name
    InvalidHealth = 103,            // missing or not one of the five values. Value: health
    HealthNormalized = 104,         // odd case or spaces, fixed. Value: health
    DuplicateTransformer = 105,     // same assetId as an earlier item. Value: the number of that item
    InvalidRegion = 106,            // missing, empty or not a string. Value: region
    InvalidReadings = 107,          // missing or not an array; imported without readings. Value: voltageReadings
    RegionNormalized = 108,         // white space around it or a run of it inside; fixed. Value: region
    NameNormalized = 109,           // white space around it or a run of it inside; fixed. Value: name

    // 2xx: one reading (import_reading_issues; the conflicts 206 and 207 go to import_conflicts)
    MalformedReading = 200,         // not a JSON object. Value: the reading
    InvalidTimestamp = 201,         // missing or not an ISO 8601 date and time. Value: timestamp
    TimestampNotOnHour = 202,       // minutes or seconds are not zero. Value: timestamp
    TimestampOutOfRange = 203,      // before the oldest partition or after the current UTC hour. Value: timestamp
    InvalidVoltage = 204,           // not a finite number, e.g. N/A, ERR, empty, null or NaN. Value: voltage
    DuplicateSameValue = 205,       // same hour again, same voltage. Value: timestamp
    DuplicateDifferentValue = 206,  // same hour again, another voltage
    DiffersFromDatabase = 207,      // the database has another voltage for that hour
    TimestampWithoutZone = 208,     // no UTC offset; read as UTC. Value: timestamp
    NegativeVoltage = 209,          // below zero. Value: voltage
    VoltageNormalized = 210,        // spaces, a plus sign, an exponent or a bare point; fixed. Value: voltage
}
