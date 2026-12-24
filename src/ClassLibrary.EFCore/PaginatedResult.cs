namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Represents a paginated result set.
/// </summary>
/// <typeparam name="T">The type of the items in the result set.</typeparam>
public class PaginatedResult<T>
{
    /// <summary>
    /// Gets or sets the total number of items.
    /// </summary>
    public int TotalItems { get; set; }

    /// <summary>
    /// Gets or sets the size of each page.
    /// </summary>
    public int PageSize { get; set; }

    /// <summary>
    /// Gets or sets the current page number.
    /// </summary>
    public int CurrentPage { get; set; }

    /// <summary>
    /// Gets the total number of pages.
    /// </summary>
    public int TotalPages => PageSize > 0 ? TotalItems / PageSize + (TotalItems % PageSize == 0 ? 0 : 1) : 0;

    /// <summary>
    /// Gets a value indicating whether a page exists before the current one.
    /// </summary>
    public bool HasPreviousPage => CurrentPage > 1;

    /// <summary>
    /// Gets a value indicating whether a page exists after the current one.
    /// </summary>
    public bool HasNextPage => CurrentPage < TotalPages;

    /// <summary>
    /// Gets or sets the items in the current page.
    /// </summary>
    public List<T> Items { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="PaginatedResult{T}"/> class.
    /// </summary>
    public PaginatedResult() => Items = [];

    /// <summary>
    /// Converts the items to another type, preserving the pagination metadata.
    /// </summary>
    /// <typeparam name="TResult">The type of the mapped items.</typeparam>
    /// <param name="selector">The mapping function applied to each item.</param>
    /// <returns>A new <see cref="PaginatedResult{T}"/> with the mapped items.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    public PaginatedResult<TResult> Map<TResult>(Func<T, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        return new PaginatedResult<TResult>
        {
            TotalItems = TotalItems,
            PageSize = PageSize,
            CurrentPage = CurrentPage,
            Items = [.. Items.Select(selector)]
        };
    }
}