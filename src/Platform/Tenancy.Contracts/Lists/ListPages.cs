namespace LegalDesk.Platform.Tenancy.Contracts.Lists;

/// <summary>
/// Reads a list export in pages from <b>one</b> ordered query (ADR-0048 §5, Spec exports §3): the database sorts the filtered set
/// once and the rows arrive forward-only, a page at a time, so each page can be described (names from other modules) before it is
/// written. Never <c>OFFSET</c>: paging with <c>Skip/Take</c> re-sorts the whole set for every page (quadratic) and each page is a
/// separate snapshot, which can skip or repeat rows saved meanwhile.
/// <para>
/// The query's reader stays open while a page is described, so the description must not use the reader's own DbContext (PostgreSQL
/// and Oracle allow one open command per connection): read on a context of its own, or describe through other modules' contexts.
/// </para>
/// </summary>
public static class ListPages
{
    /// <summary>Rows per page.</summary>
    public const int Size = 2_000;

    /// <summary>The rows of <paramref name="rows"/> in pages of at most <paramref name="size"/>, in order.</summary>
    public static async IAsyncEnumerable<IReadOnlyList<T>> ChunkAsync<T>(
        IAsyncEnumerable<T> rows, int size = Size, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        var page = new List<T>(size);
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            page.Add(row);
            if (page.Count == size)
            {
                yield return page;
                page = new List<T>(size);
            }
        }

        if (page.Count > 0)
        {
            yield return page;
        }
    }

    /// <summary>Every row of <paramref name="rows"/>, each page passed through <paramref name="describe"/> as it is read.</summary>
    public static async IAsyncEnumerable<TView> DescribeAsync<T, TView>(
        IAsyncEnumerable<T> rows, Func<IReadOnlyList<T>, CancellationToken, Task<IReadOnlyList<TView>>> describe, int size = Size,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var page in ChunkAsync(rows, size, cancellationToken))
        {
            foreach (var view in await describe(page, cancellationToken))
            {
                yield return view;
            }
        }
    }
}
