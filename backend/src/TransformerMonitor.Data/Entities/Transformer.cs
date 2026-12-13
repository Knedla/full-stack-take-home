namespace TransformerMonitor.Data.Entities;

public class Transformer
{
    public int Id { get; set; }                 // assetId from the source file
    public string? Name { get; set; }           // null until a file brings a valid one (102)
    public string? Region { get; set; }         // null until a file brings a valid one (106)
    public Health? Health { get; set; }         // null until a file brings a valid one (103)
}
