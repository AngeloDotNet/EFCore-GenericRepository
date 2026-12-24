namespace ClassLibrary.EFCore.Specifications;

/// <summary>
/// Base class for specifications. Derive from it and configure the query in the constructor using the protected methods.
/// </summary>
/// <example>
/// <code>
/// public class ActiveAdultsSpecification : Specification&lt;Person&gt;
/// {
///     public ActiveAdultsSpecification(int page, int size)
///     {
///         Where(p => p.IsActive);
///         Where(p => p.Age >= 18);
///         AddInclude(q => q.Include(p => p.Address));
///         OrderBy(p => p.Name);
///         Paginate(page, size);
///     }
/// }
/// </code>
/// </example>
/// <typeparam name="T">The entity type.</typeparam>
public abstract class Specification<T> : ISpecification<T> where T : class
{
    private readonly List<Expression<Func<T, bool>>> criteria = [];
    private readonly List<Func<IQueryable<T>, IIncludableQueryable<T, object?>>> includes = [];
    private readonly List<OrderingExpression<T>> orderings = [];

    /// <inheritdoc />
    public IReadOnlyList<Expression<Func<T, bool>>> Criteria => criteria;

    /// <inheritdoc />
    public IReadOnlyList<Func<IQueryable<T>, IIncludableQueryable<T, object?>>> Includes => includes;

    /// <inheritdoc />
    public IReadOnlyList<OrderingExpression<T>> Orderings => orderings;

    /// <inheritdoc />
    public int? PageNumber { get; private set; }

    /// <inheritdoc />
    public int? PageSize { get; private set; }

    /// <inheritdoc />
    public bool AsTracking { get; private set; }

    /// <inheritdoc />
    public bool AsSplitQuery { get; private set; }

    /// <inheritdoc />
    public bool IgnoreQueryFilters { get; private set; }

    /// <summary>
    /// Adds a filter. Calling it several times combines the filters with a logical AND.
    /// </summary>
    /// <param name="predicate">The filter expression.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    protected void Where(Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        criteria.Add(predicate);
    }

    /// <summary>
    /// Adds an include. Use <c>Include</c> and <c>ThenInclude</c> inside <paramref name="include"/>.
    /// </summary>
    /// <param name="include">The function that includes related entities.</param>
    /// <exception cref="ArgumentNullException"><paramref name="include"/> is <see langword="null"/>.</exception>
    protected void AddInclude(Func<IQueryable<T>, IIncludableQueryable<T, object?>> include)
    {
        ArgumentNullException.ThrowIfNull(include);

        includes.Add(include);
    }

    /// <summary>
    /// Sets the primary ordering in ascending order, replacing any previous ordering.
    /// </summary>
    /// <param name="keySelector">The expression selecting the sort key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    protected void OrderBy(Expression<Func<T, object>> keySelector) => SetPrimaryOrdering(keySelector, false);

    /// <summary>
    /// Sets the primary ordering in descending order, replacing any previous ordering.
    /// </summary>
    /// <param name="keySelector">The expression selecting the sort key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    protected void OrderByDescending(Expression<Func<T, object>> keySelector) => SetPrimaryOrdering(keySelector, true);

    /// <summary>
    /// Adds a secondary ordering in ascending order.
    /// </summary>
    /// <param name="keySelector">The expression selecting the sort key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No primary ordering has been set.</exception>
    protected void ThenBy(Expression<Func<T, object>> keySelector) => AddSecondaryOrdering(keySelector, false);

    /// <summary>
    /// Adds a secondary ordering in descending order.
    /// </summary>
    /// <param name="keySelector">The expression selecting the sort key.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No primary ordering has been set.</exception>
    protected void ThenByDescending(Expression<Func<T, object>> keySelector) => AddSecondaryOrdering(keySelector, true);

    /// <summary>
    /// Enables paging. When no ordering is configured the repository orders by the entity identifier.
    /// </summary>
    /// <param name="pageNumber">The one-based page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageNumber"/> or <paramref name="pageSize"/> is less than 1.</exception>
    protected void Paginate(int pageNumber, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        PageNumber = pageNumber;
        PageSize = pageSize;
    }

    /// <summary>
    /// Makes the returned entities tracked by the context.
    /// </summary>
    protected void EnableTracking() => AsTracking = true;

    /// <summary>
    /// Splits the query into one SQL query per collection include (relational providers only).
    /// </summary>
    protected void EnableSplitQuery() => AsSplitQuery = true;

    /// <summary>
    /// Ignores the global query filters, for example to read logically deleted entities.
    /// </summary>
    protected void DisableQueryFilters() => IgnoreQueryFilters = true;

    private void SetPrimaryOrdering(Expression<Func<T, object>> keySelector, bool descending)
    {
        ArgumentNullException.ThrowIfNull(keySelector);

        orderings.Clear();
        orderings.Add(new OrderingExpression<T>(keySelector, descending));
    }

    private void AddSecondaryOrdering(Expression<Func<T, object>> keySelector, bool descending)
    {
        ArgumentNullException.ThrowIfNull(keySelector);

        if (orderings.Count == 0)
        {
            throw new InvalidOperationException("A secondary ordering requires a primary ordering.");
        }

        orderings.Add(new OrderingExpression<T>(keySelector, descending));
    }
}
