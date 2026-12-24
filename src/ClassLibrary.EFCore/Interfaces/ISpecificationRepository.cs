namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// An <see cref="IRepository{TEntity, TKey}"/> that can also run queries described by an <see cref="ISpecification{T}"/>.
/// It is optional: it is only registered when <c>AddSpecificationSupport()</c> is called, and inject it only where specifications are needed.
/// </summary>
/// <typeparam name="TEntity">The entity type; must be a reference type implementing <see cref="IEntity{TKey}"/> with a parameterless constructor.</typeparam>
/// <typeparam name="TKey">The type of the entity identifier.</typeparam>
public interface ISpecificationRepository<TEntity, TKey> : IRepository<TEntity, TKey>
    where TEntity : class, IEntity<TKey>, new()
{
    /// <summary>
    /// Retrieves the entities that satisfy a specification (filters, includes, ordering, paging and query options).
    /// </summary>
    /// <param name="specification">The specification describing the query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is a read-only list of entities. When the specification is paged only that page is returned.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    Task<IReadOnlyList<TEntity>> GetAllAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the first entity that satisfies a specification, or <see langword="null"/> when none does. Paging is ignored.
    /// </summary>
    /// <param name="specification">The specification describing the query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the first matching entity, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    Task<TEntity?> FirstOrDefaultAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the entities that satisfy the filters of a specification. Includes, ordering and paging are ignored.
    /// </summary>
    /// <param name="specification">The specification describing the query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the number of matching entities.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    Task<int> CountAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether any entity satisfies the filters of a specification.
    /// </summary>
    /// <param name="specification">The specification describing the query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is <see langword="true"/> if at least one entity matches; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    Task<bool> AnyAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves one page of the entities that satisfy a specification together with the total count. When the specification
    /// has no ordering, results are ordered by <see cref="IEntity{TKey}.Id"/> so that pages are deterministic.
    /// </summary>
    /// <param name="specification">The specification describing the query; it must define paging.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the requested page and its metadata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specification"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The specification does not define paging.</exception>
    Task<PaginatedResult<TEntity>> GetPagedAsync(ISpecification<TEntity> specification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a repository over the same context whose queries also return the logically deleted entities
    /// (global query filters are ignored), keeping the specification support.
    /// </summary>
    /// <returns>A repository that includes the logically deleted entities in its queries.</returns>
    new ISpecificationRepository<TEntity, TKey> IncludingDeleted();
}
