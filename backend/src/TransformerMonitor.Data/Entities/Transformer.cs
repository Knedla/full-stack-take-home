namespace TransformerMonitor.Data.Entities;

public class Transformer
{
    public int Id { get; set; }                 // assetId from the source file
    public required string Name { get; set; }
    public string? Region { get; set; }         // missing for some transformers in the sample
    public Health Health { get; set; }
}
