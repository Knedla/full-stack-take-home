using System.ComponentModel;
using Microsoft.AspNetCore.Mvc;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Api.Transformers;

// The query parameters of GET /api/transformers; TransformersRequestValidator checks them. The attributes go on
// the properties: on the constructor parameters, [Description] makes /openapi/v1.json fail with an
// InvalidCastException.
public record TransformersRequest(
    [property: FromQuery(Name = TransformersRequest.Names.Page)]
    [property: Description("Page number, from 1. A page past the last one is empty.")]
    int Page = 1,
    [property: FromQuery(Name = TransformersRequest.Names.PageSize)]
    [property: Description("Rows per page, up to Limits.MaxPageSize from /api/meta. Default: Limits.DefaultPageSize.")]
    int? PageSize = null,
    [property: FromQuery(Name = TransformersRequest.Names.Search)]
    [property: Description("Part of the name, case ignored.")]
    string? Search = null,
    [property: FromQuery(Name = TransformersRequest.Names.Region)]
    [property: Description("Only these regions. Repeat the parameter for more than one.")]
    string[]? Region = null,
    [property: FromQuery(Name = TransformersRequest.Names.Health)]
    [property: Description("Only these health values. Repeat the parameter for more than one.")]
    Health[]? Health = null,
    [property: FromQuery(Name = TransformersRequest.Names.Sort)]
    [property: Description("Column to sort by.")]
    TransformerSort Sort = TransformerSort.Name,
    [property: FromQuery(Name = TransformersRequest.Names.Direction)]
    [property: Description("Sort direction.")]
    SortDirection Direction = SortDirection.Asc,
    [property: FromQuery(Name = TransformersRequest.Names.IncludeTotal)]
    [property: Description("Also count the matching rows on all pages (Total). Counting reads every matching " +
        "row, so ask for it when the search or the filters change: paging and sorting keep the same Total.")]
    bool IncludeTotal = false)
{
    // The names in the query string, also the keys of the validation errors. Without FromQuery a parameter
    // would take its property's name (Page, PageSize), unlike the camelCase JSON.
    public static class Names
    {
        public const string Page = "page";
        public const string PageSize = "pageSize";
        public const string Search = "search";
        public const string Region = "region";
        public const string Health = "health";
        public const string Sort = "sort";
        public const string Direction = "direction";
        public const string IncludeTotal = "includeTotal";
    }

    // Rows per page: the requested size, or the default from the limits.
    public int Size(LimitOptions limits) => PageSize ?? limits.DefaultPageSize;
}
