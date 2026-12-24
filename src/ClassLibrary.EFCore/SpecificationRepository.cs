namespace ClassLibrary.EFCore;

/// <summary>
/// A <see cref="Repository{TEntity, TKey}"/> that also supports queries described by an <see cref="ISpecification{T}"/>.
/// Use it only where specifications are needed; the plain <see cref="Repository{TEntity, TKey}"/> does not depend on them.
/// </summary>
/// <typeparam name="TEntity">The entity type managed by the repository; must implement <see cref="IEntity{TKey}"/>, be a reference type, and have
/// a parameterless constructor.</typeparam>
/// <typeparam name="TKey">The type of the entity identifier.</typeparam>
/// <param name="dbContext">The Entity Framework Core <see cref="DbContext"/> used to access the database; must not be <see langword="null"/>.</param>
/// <param name="options">Optional repository settings; defaults are used when <see langword="null"/>.</param>
/// <param name="timeProvider">The clock used to stamp logical deletions; <see cref="TimeProvider.System"/> when <see langword="null"/>.</param>
/// <param name="currentUserProvider">The optional source of the user recorded in <see cref="ISoftDelete.DeletedBy"/>.</param>
public class SpecificationRepository<TEntity, TKey>(DbContext dbContext, RepositoryOptions? options = null, TimeProvider? timeProvider = null,
    ICurrentUserProvider? currentUserProvider = null) : Repository<TEntity, TKey>(dbContext, options, timeProvider, currentUserProvider),
    ISpecificationRepository<TEntity, TKey> where TEntity : class, IEntity<TKey>, new()
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<TEntity>> GetAllAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        var query = ApplySpecification(specification, forResult: true);

        if (specification.PageNumber is { } pageNumber && specification.PageSize is { } pageSize)
        {
            query = ApplyPaging(query, specification, pageNumber, pageSize);
        }

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TEntity?> FirstOrDefaultAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return await ApplySpecification(specification, forResult: true).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<int> CountAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return await ApplySpecification(specification, forResult: false).CountAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> AnyAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return await ApplySpecification(specification, forResult: false).AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PaginatedResult<TEntity>> GetPagedAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification.PageNumber is not { } pageNumber || specification.PageSize is not { } pageSize)
        {
            throw new InvalidOperationException("The specification does not define paging: call Paginate in its constructor.");
        }

        var skip = (long)(pageNumber - 1) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, int.MaxValue, nameof(specification));

        var totalItems = await ApplySpecification(specification, forResult: false).CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await ApplyPaging(ApplySpecification(specification, forResult: true), specification, pageNumber, pageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new PaginatedResult<TEntity>
        {
            CurrentPage = pageNumber,
            PageSize = pageSize,
            TotalItems = totalItems,
            Items = items
        };
    }

    /// <inheritdoc cref="IRepository{TEntity, TKey}.IncludingDeleted" />
    public new ISpecificationRepository<TEntity, TKey> IncludingDeleted() => (SpecificationRepository<TEntity, TKey>)CreateDeletedAwareView();

    /// <inheritdoc />
    protected override Repository<TEntity, TKey> CreateView() => new SpecificationRepository<TEntity, TKey>(DbContext, Options, Clock, UserProvider);

    /// <summary>
    /// Builds the query described by the specification. Includes, ordering, tracking and split query are only applied when
    /// <paramref name="forResult"/> is <see langword="true"/>: counts and existence checks only need the filters.
    /// </summary>
    private IQueryable<TEntity> ApplySpecification(ISpecification<TEntity> specification, bool forResult)
    {
        var query = Set;

        if (specification.IgnoreQueryFilters)
        {
            query = query.IgnoreQueryFilters();
        }

        if (!forResult || !specification.AsTracking)
        {
            query = query.AsNoTracking();
        }

        if (forResult)
        {
            foreach (var include in specification.Includes)
            {
                query = include(query);
            }
        }

        foreach (var criterion in specification.Criteria)
        {
            query = query.Where(criterion);
        }

        if (!forResult)
        {
            return query;
        }

        if (specification.AsSplitQuery)
        {
            query = query.AsSplitQuery();
        }

        IOrderedQueryable<TEntity>? ordered = null;

        foreach (var ordering in specification.Orderings)
        {
            ordered = (ordered, ordering.Descending) switch
            {
                (null, false) => query.OrderBy(ordering.KeySelector),
                (null, true) => query.OrderByDescending(ordering.KeySelector),
                (_, false) => ordered.ThenBy(ordering.KeySelector),
                (_, true) => ordered.ThenByDescending(ordering.KeySelector)
            };
        }

        return ordered ?? query;
    }

    /// <summary>
    /// Applies skip/take; paging needs a deterministic order, so the identifier is used when the specification has none.
    /// </summary>
    private static IQueryable<TEntity> ApplyPaging(IQueryable<TEntity> query, ISpecification<TEntity> specification, int pageNumber, int pageSize)
    {
        var skip = (long)(pageNumber - 1) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, int.MaxValue, nameof(specification));

        if (specification.Orderings.Count == 0)
        {
            query = query.OrderBy(e => e.Id);
        }

        return query.Skip((int)skip).Take(pageSize);
    }
}
