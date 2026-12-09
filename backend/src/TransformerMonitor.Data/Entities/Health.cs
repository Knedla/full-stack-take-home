namespace TransformerMonitor.Data.Entities;

// Stored as smallint, so sorting by health goes from worst to best.
public enum Health : short
{
    Critical = 1,
    Poor = 2,
    Fair = 3,
    Good = 4,
    Excellent = 5,
}
