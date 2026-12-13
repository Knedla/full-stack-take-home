using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Api.Transformers;

// One page of the transformer table. Total counts the rows that match the filters, on all pages; it is null
// unless the request asked for it (includeTotal).
public record TransformerPage(IReadOnlyList<TransformerRow> Items, int Page, int PageSize, int? Total);

// Name, region and health are null until a file brings a valid value.
public record TransformerRow(int Id, string? Name, string? Region, Health? Health);
