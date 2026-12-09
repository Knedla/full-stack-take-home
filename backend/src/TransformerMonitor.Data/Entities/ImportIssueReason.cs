namespace TransformerMonitor.Data.Entities;

// Why the importer skipped or fixed something. Stored as smallint and grouped by
// hundreds, like HTTP status codes: add new reasons at the end of their group, never renumber.
public enum ImportIssueReason : short
{
    // 1xx: the transformer item
    MalformedItem = 100,            // not a JSON object, or readings is not an array
    InvalidAssetId = 101,           // missing or not an integer
    InvalidName = 102,              // missing or empty
    InvalidHealth = 103,            // missing or not one of the five values
    HealthNormalized = 104,         // odd case or spaces, fixed
    DuplicateTransformer = 105,     // same assetId as an earlier item

    // 2xx: one reading
    MalformedReading = 200,         // not a JSON object
    InvalidTimestamp = 201,         // missing or not a date and time
    TimestampNotOnHour = 202,       // minutes or seconds are not zero
    TimestampOutOfRange = 203,      // before the oldest partition or over a day ahead
    InvalidVoltage = 204,           // e.g. N/A, ERR, empty or null
    DuplicateSameValue = 205,       // same hour again, same voltage
    DuplicateDifferentValue = 206,  // same hour again, another voltage
    DiffersFromDatabase = 207,      // the database has another voltage for that hour
}
