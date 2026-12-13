using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TransformerMonitor.Data;
using TransformerMonitor.Data.Entities;

namespace TransformerMonitor.Api.Transformers;

// The database queries of the transformer table. Search, filters, sorting and paging all run in the database.
public class TransformerQueries(AppDbContext db)
{
    // One page of the transformers that match the request, with size rows at most.
    public async Task<TransformerPage> GetPageAsync(TransformersRequest request, int size, CancellationToken ct)
    {
        var page = request.Page;
        var transformers = db.Transformers.AsQueryable();

        var text = request.Search?.Trim();
        // LIKE '%text%' on the trigram index. The name's collation ignores case, and EF escapes %, _ and \ in
        // the text, so they match only themselves.
        if (!string.IsNullOrEmpty(text))
            transformers = transformers.Where(t => t.Name!.Contains(text));
        if (request.Region is { Length: > 0 } regions)
            transformers = transformers.Where(t => regions.Contains(t.Region!));
        if (request.Health is { Length: > 0 } healths)
            transformers = transformers.Where(t => healths.Contains(t.Health!.Value));

        // Counting reads every matching row, so it runs only when the request asks for it.
        int? total = request.IncludeTotal ? await transformers.CountAsync(ct) : null;

        // A page past the end is empty without asking the database, which would read every row before it.
        // Without the count, only an offset that Skip cannot take (over int.MaxValue) is known to be past it.
        var offset = (long)(page - 1) * size;
        if (offset >= (total ?? int.MaxValue))
            return new TransformerPage([], page, size, total);

        // The sort column's index includes the other columns, so the page and every row its offset skips come
        // from the index alone. Without them, each skipped row was also a table read: the last page of 100,000
        // transformers by name read 100,570 pages instead of 738.
        var items = await Order(transformers, request.Sort, request.Direction)
            .Skip((int)offset)
            .Take(size)
            .Select(t => new TransformerRow(t.Id, t.Name, t.Region, t.Health))
            .ToListAsync(ct);

        return new TransformerPage(items, page, size, total);
    }

    private static IOrderedQueryable<Transformer> Order(
        IQueryable<Transformer> transformers, TransformerSort sort, SortDirection direction)
    {
        return sort switch
        {
            TransformerSort.Region => By(t => t.Region),
            TransformerSort.Health => By(t => t.Health),
            _ => By(t => t.Name),
        };

        // The id breaks ties, so the order is the same on every request. Both columns go the same way, so
        // the (column, id) index reads the page in either direction without sorting.
        IOrderedQueryable<Transformer> By<TKey>(Expression<Func<Transformer, TKey>> column) =>
            direction == SortDirection.Desc
                ? transformers.OrderByDescending(column).ThenByDescending(t => t.Id)
                : transformers.OrderBy(column).ThenBy(t => t.Id);
    }
}
