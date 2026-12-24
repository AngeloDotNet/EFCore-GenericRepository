namespace ClassLibrary.EFCore.Specifications;

/// <summary>
/// Describes a reusable query over entities of type <typeparamref name="T"/>: filters, includes, ordering, paging and query options.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
public interface ISpecification<T> where T : class
{
    /// <summary>
    /// Gets the filter expressions; an entity must satisfy all of them.
    /// </summary>
    IReadOnlyList<Expression<Func<T, bool>>> Criteria { get; }

    /// <summary>
    /// Gets the functions that include related entities.
    /// </summary>
    IReadOnlyList<Func<IQueryable<T>, IIncludableQueryable<T, object?>>> Includes { get; }

    /// <summary>
    /// Gets the ordering criteria; the first one is the primary ordering, the following ones are secondary orderings.
    /// </summary>
    IReadOnlyList<OrderingExpression<T>> Orderings { get; }

    /// <summary>
    /// Gets the one-based page number, or <see langword="null"/> when the specification is not paged.
    /// </summary>
    int? PageNumber { get; }

    /// <summary>
    /// Gets the page size, or <see langword="null"/> when the specification is not paged.
    /// </summary>
    int? PageSize { get; }

    /// <summary>
    /// Gets a value indicating whether the returned entities must be tracked by the context.
    /// </summary>
    bool AsTracking { get; }

    /// <summary>
    /// Gets a value indicating whether the query must be split into one SQL query per collection include. Only relevant for relational providers.
    /// </summary>
    bool AsSplitQuery { get; }

    /// <summary>
    /// Gets a value indicating whether global query filters (for example the soft delete filter) must be ignored.
    /// </summary>
    bool IgnoreQueryFilters { get; }
}
