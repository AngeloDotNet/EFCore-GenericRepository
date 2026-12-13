namespace ClassLibrary.EFCore.Extensions;

/// <summary>
/// Provides extension methods for composing and paginating <see cref="IQueryable{T}"/> queries.
/// </summary>
public static class QueryableExtensions
{
    /// <summary>
    /// Applies <paramref name="predicate"/> only when <paramref name="condition"/> is <see langword="true"/>,
    /// which keeps optional filters readable.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The query to filter.</param>
    /// <param name="condition">Whether the filter must be applied.</param>
    /// <param name="predicate">The filter expression.</param>
    /// <returns>The filtered query when the condition is met; otherwise <paramref name="source"/> unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static IQueryable<T> WhereIf<T>(this IQueryable<T> source, bool condition, Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(predicate);

        return condition ? source.Where(predicate) : source;
    }

    /// <summary>
    /// Executes <paramref name="source"/> and returns one page of results together with the total item count.
    /// </summary>
    /// <remarks>Apply an ordering to <paramref name="source"/> before calling this method, otherwise pages are not deterministic.</remarks>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The (ordered) query to paginate.</param>
    /// <param name="pageNumber">The page number to retrieve (1-based).</param>
    /// <param name="pageSize">The size of the page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the requested page and its metadata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageNumber"/> or <paramref name="pageSize"/> is less than 1, or the offset exceeds <see cref="int.MaxValue"/>.</exception>
    public static async Task<PaginatedResult<T>> ToPaginatedResultAsync<T>(this IQueryable<T> source, int pageNumber, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var skip = (long)(pageNumber - 1) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, int.MaxValue, nameof(pageNumber));

        var totalItems = await source.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await source.Skip((int)skip).Take(pageSize).ToListAsync(cancellationToken).ConfigureAwait(false);

        return new PaginatedResult<T>
        {
            CurrentPage = pageNumber,
            PageSize = pageSize,
            TotalItems = totalItems,
            Items = items
        };
    }
}
