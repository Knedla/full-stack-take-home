namespace TransformerMonitor.Data.Entities;

// One row per transformer and UTC day.
public class VoltageDay
{
    // Used by the model and by the SQL that manages the monthly partitions.
    public const string TableName = "voltage_days";

    public int TransformerId { get; set; }
    public DateOnly Day { get; set; }           // UTC

    // Voltages[h] is the reading at UTC hour h; null or past the end means no reading.
    // In SQL the same value is voltages[h + 1].
    public float?[] Voltages { get; set; } = [];

    // Computed by the database from Voltages, read-only here.
    public double VoltageSum { get; private set; }
    public float VoltageMin { get; private set; }
    public float VoltageMax { get; private set; }
    public short ReadingCount { get; private set; }
}
