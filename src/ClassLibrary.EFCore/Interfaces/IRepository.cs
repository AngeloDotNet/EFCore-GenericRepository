namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Defines generic CRUD, query, batch and bulk operations for entities of type <typeparamref name="TEntity"/>.
/// </summary>
/// <typeparam name="TEntity">The entity type; must be a reference type implementing <see cref="IEntity{TKey}"/> with a parameterless constructor.</typeparam>
/// <typeparam name="TKey">The type of the entity identifier.</typeparam>
public interface IRepository<TEntity, TKey>
    where TEntity : class, IEntity<TKey>, new()
{
    /// <summary>
    /// Retrieves all entities asynchronously with optional filtering, ordering, and including related entities.
    /// The result is materialized to an <see cref="IReadOnlyList{T}"/> to avoid deferred execution issues
    /// and to make it safe to use outside of the DbContext lifetime. Entities are not tracked.
    /// </summary>
    /// <param name="includes">A function to include related entities.</param>
    /// <param name="filter">A filter expression to apply.</param>
    /// <param name="orderBy">An expression to order the results.</param>
    /// <param name="ascending">A boolean indicating whether the order should be ascending.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="thenBy">An optional secondary ordering expression; requires <paramref name="orderBy"/>.</param>
    /// <param name="thenByAscending">A boolean indicating whether the secondary order should be ascending.</param>
    /// <param name="asTracking">When <see langword="true"/>, the returned entities are tracked by the context; by default they are not.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains a materialized read-only list of <typeparamref name="TEntity"/>.
    /// </returns>
    Task<IReadOnlyList<TEntity>> GetAllAsync(Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true,
        CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false);

    /// <summary>
    /// Returns the entity set as a composable query, for projections and custom queries the other methods do not cover.
    /// Query filters (such as the soft delete filter) are applied. The query is deferred: it runs when enumerated.
    /// </summary>
    /// <param name="asTracking">When <see langword="true"/>, the returned entities are tracked by the context; by default they are not.</param>
    /// <returns>An <see cref="IQueryable{T}"/> over the entity set.</returns>
    IQueryable<TEntity> Query(bool asTracking = false);

    /// <summary>
    /// Streams the entities matching the specified criteria one at a time, without materializing the whole list.
    /// Entities are not tracked. The connection stays open until the enumeration completes or is disposed.
    /// </summary>
    /// <param name="includes">A function to include related entities.</param>
    /// <param name="filter">A filter expression to apply.</param>
    /// <param name="orderBy">An expression to order the results.</param>
    /// <param name="ascending">A boolean indicating whether the order should be ascending.</param>
    /// <param name="thenBy">An optional secondary ordering expression; requires <paramref name="orderBy"/>.</param>
    /// <param name="thenByAscending">A boolean indicating whether the secondary order should be ascending.</param>
    /// <param name="cancellationToken">The cancellation token, honored while enumerating.</param>
    /// <returns>An asynchronous sequence of <typeparamref name="TEntity"/>.</returns>
    IAsyncEnumerable<TEntity> StreamAllAsync(Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves an entity by its identifier asynchronously. The entity is not tracked.
    /// </summary>
    /// <param name="id">The identifier of the entity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains the entity if found; otherwise, <see langword="null" />.</returns>
    Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the first entity matching the specified criteria, or <see langword="null"/> when none matches.
    /// </summary>
    /// <param name="filter">A filter expression to apply; when <see langword="null"/> the first entity of the set is returned.</param>
    /// <param name="includes">A function to include related entities.</param>
    /// <param name="asTracking">When <see langword="true"/>, the returned entity is tracked by the context so it can be modified and saved through the unit of work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the first matching entity, or <see langword="null"/>.</returns>
    Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? filter = null,
        Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null, bool asTracking = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether any entity matches the specified filter.
    /// </summary>
    /// <param name="filter">A filter expression to apply; when <see langword="null"/> checks whether the set contains any entity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is <see langword="true"/> if at least one entity matches; otherwise <see langword="false"/>.</returns>
    Task<bool> AnyAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the entities matching the specified filter.
    /// </summary>
    /// <param name="filter">A filter expression to apply; when <see langword="null"/> all entities are counted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the number of matching entities.</returns>
    Task<int> CountAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves an entity by its identifier, optionally including related entities and tracking it.
    /// </summary>
    /// <param name="id">The identifier of the entity.</param>
    /// <param name="includes">A function to include related entities.</param>
    /// <param name="asTracking">When <see langword="true"/>, the returned entity is tracked by the context.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the entity if found; otherwise <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    Task<TEntity?> GetByIdAsync(TKey id, Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes,
        bool asTracking = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the entities with the given identifiers in a single query. Identifiers that do not exist are ignored.
    /// </summary>
    /// <param name="ids">The identifiers to look for.</param>
    /// <param name="includes">A function to include related entities.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is a read-only list of the entities found, without a guaranteed order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ids"/> is <see langword="null"/>.</exception>
    Task<IReadOnlyList<TEntity>> GetByIdsAsync(IEnumerable<TKey> ids,
        Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether an entity with the given identifier exists.
    /// </summary>
    /// <param name="id">The identifier of the entity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is <see langword="true"/> if the entity exists; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    Task<bool> ExistsAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads an entity by its identifier and locks its row (pessimistic concurrency) until the current transaction ends,
    /// so that other transactions cannot update it or lock it in the meantime. The returned entity is tracked, ready to be modified.
    /// </summary>
    /// <remarks>Requires an active transaction (see <see cref="IUnitOfWork.BeginTransactionAsync(CancellationToken)"/> and
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync(Func{CancellationToken, Task}, CancellationToken)"/>) and a provider
    /// with row lock support: SQL Server (<c>UPDLOCK, ROWLOCK</c>), PostgreSQL and MySQL (<c>FOR UPDATE</c>). Only entities with a single-column primary key are supported.
    /// Keep the transaction short: a long one blocks other writers and can cause deadlocks.</remarks>
    /// <param name="id">The identifier of the entity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the locked, tracked entity, or <see langword="null"/> if it does not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no active transaction, or the entity type has no single-column primary key mapped to a table.</exception>
    /// <exception cref="NotSupportedException">The database provider does not support row locks.</exception>
    Task<TEntity?> GetByIdForUpdateAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a projection of the entities, loading only the columns needed by <paramref name="selector"/>.
    /// Results are not tracked.
    /// </summary>
    /// <typeparam name="TResult">The projected type, for example a DTO.</typeparam>
    /// <param name="selector">The projection expression, translated to SQL.</param>
    /// <param name="filter">A filter expression to apply.</param>
    /// <param name="orderBy">An expression to order the results (applied to the entity, before the projection).</param>
    /// <param name="ascending">A boolean indicating whether the order should be ascending.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is a read-only list of projected values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    Task<IReadOnlyList<TResult>> GetProjectedAsync<TResult>(Expression<Func<TEntity, TResult>> selector,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the entity when no entity with the same identifier exists; otherwise updates it (upsert).
    /// </summary>
    /// <param name="entity">The entity to create or update.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is <see langword="true"/> if the entity was created, <see langword="false"/> if it was updated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task<bool> AddOrUpdateAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new entity asynchronously. The entity remains tracked by the context; database-generated values are set on it.
    /// </summary>
    /// <param name="entity">The entity to create.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task CreateAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates multiple entities asynchronously in a single save operation.
    /// </summary>
    /// <param name="entities">The entities to create.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task CreateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing entity asynchronously. All scalar properties are marked as modified.
    /// </summary>
    /// <param name="entity">The entity to update.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateConcurrencyException">The row was modified or deleted by another process.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task UpdateAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates multiple entities asynchronously in a single save operation.
    /// </summary>
    /// <param name="entities">The entities to update.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateConcurrencyException">A row was modified or deleted by another process.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task UpdateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an entity asynchronously.
    /// </summary>
    /// <param name="entity">The entity to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an entity by its identifier asynchronously. The row is not loaded, except for entities with a concurrency token (see <c>remarks</c> of the implementation).
    /// </summary>
    /// <param name="id">The identifier of the entity to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="DbUpdateConcurrencyException">No row with the given identifier exists.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task DeleteByIdAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes multiple entities asynchronously in a single save operation.
    /// </summary>
    /// <param name="entities">The entities to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task DeleteRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default);

    /// <summary>
    /// Physically removes an entity, even when it implements <see cref="ISoftDelete"/> and soft delete is enabled.
    /// </summary>
    /// <param name="entity">The entity to remove.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateException">Saving the changes failed.</exception>
    Task HardDeleteAsync(TEntity entity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Physically removes the entity with the given identifier, even when it implements <see cref="ISoftDelete"/> and soft delete is enabled.
    /// </summary>
    /// <param name="id">The identifier of the entity to remove.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="DbUpdateConcurrencyException">No row with the given identifier exists.</exception>
    Task HardDeleteByIdAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores a logically deleted entity by clearing <see cref="ISoftDelete.IsDeleted"/>, <see cref="ISoftDelete.DeletedAt"/> and <see cref="ISoftDelete.DeletedBy"/>.
    /// </summary>
    /// <param name="id">The identifier of the entity to restore.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><typeparamref name="TEntity"/> does not implement <see cref="ISoftDelete"/>.</exception>
    /// <exception cref="DbUpdateConcurrencyException">No row with the given identifier exists.</exception>
    Task RestoreAsync(TKey id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a repository over the same context whose queries also return the logically deleted entities
    /// (global query filters are ignored). Write operations behave as in the original repository.
    /// </summary>
    /// <returns>A repository that includes the logically deleted entities in its queries.</returns>
    IRepository<TEntity, TKey> IncludingDeleted();

    /// <summary>
    /// Updates all entities matching <paramref name="filter"/> directly in the database with a single statement
    /// (<c>ExecuteUpdate</c>). Change tracking, <c>SaveChanges</c> and <see cref="RepositoryOptions.AutoSave"/> are bypassed.
    /// </summary>
    /// <param name="filter">The filter selecting the rows to update.</param>
    /// <param name="setters">An action that configures the property assignments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the number of rows updated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> or <paramref name="setters"/> is <see langword="null"/>.</exception>
    Task<int> ExecuteUpdateAsync(Expression<Func<TEntity, bool>> filter, Action<UpdateSettersBuilder<TEntity>> setters,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes all entities matching <paramref name="filter"/> directly in the database with a single statement
    /// (<c>ExecuteDelete</c>). Change tracking, <c>SaveChanges</c> and <see cref="RepositoryOptions.AutoSave"/> are bypassed.
    /// </summary>
    /// <param name="filter">The filter selecting the rows to delete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the number of rows deleted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
    Task<int> ExecuteDeleteAsync(Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a paginated result of entities asynchronously with optional filtering, ordering, and including related entities.
    /// When no <paramref name="orderBy"/> is supplied, results are ordered by <see cref="IEntity{TKey}.Id"/> so that pages are deterministic.
    /// </summary>
    /// <param name="pageNumber">The page number to retrieve (1-based).</param>
    /// <param name="pageSize">The size of the page.</param>
    /// <param name="includes">A function to include related entities in the query.</param>
    /// <param name="filter">A filter expression to apply to the entities.</param>
    /// <param name="orderBy">An expression to order the results.</param>
    /// <param name="ascending">A boolean indicating whether the order should be ascending.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="thenBy">An optional secondary ordering expression; requires <paramref name="orderBy"/>.</param>
    /// <param name="thenByAscending">A boolean indicating whether the secondary order should be ascending.</param>
    /// <param name="asTracking">When <see langword="true"/>, the returned entities are tracked by the context; by default they are not.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains a <see cref="PaginatedResult{TEntity}"/>
    /// with the paginated entities.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageNumber"/> or <paramref name="pageSize"/> is less than 1, or the requested offset exceeds <see cref="int.MaxValue"/>.</exception>
    Task<PaginatedResult<TEntity>> GetAllPagingAsync(int pageNumber, int pageSize, Func<IQueryable<TEntity>,
        IIncludableQueryable<TEntity, object?>>? includes = null, Expression<Func<TEntity, bool>>? filter = null,
        Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true, CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false);

    /// <summary>
    /// Same as <see cref="GetAllPagingAsync"/>, under the more common name: retrieves a paginated result of entities with optional
    /// filtering, ordering and including related entities. When no <paramref name="orderBy"/> is supplied, results are ordered by
    /// <see cref="IEntity{TKey}.Id"/> so that pages are deterministic.
    /// </summary>
    /// <param name="pageNumber">The page number to retrieve (1-based).</param>
    /// <param name="pageSize">The size of the page.</param>
    /// <param name="includes">A function to include related entities in the query.</param>
    /// <param name="filter">A filter expression to apply to the entities.</param>
    /// <param name="orderBy">An expression to order the results.</param>
    /// <param name="ascending">A boolean indicating whether the order should be ascending.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="thenBy">An optional secondary ordering expression; requires <paramref name="orderBy"/>.</param>
    /// <param name="thenByAscending">A boolean indicating whether the secondary order should be ascending.</param>
    /// <param name="asTracking">When <see langword="true"/>, the returned entities are tracked by the context; by default they are not.</param>
    /// <returns>A task whose result is the requested page and its metadata.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageNumber"/> or <paramref name="pageSize"/> is less than 1, or the requested offset exceeds <see cref="int.MaxValue"/>.</exception>
    Task<PaginatedResult<TEntity>> GetPagedAsync(int pageNumber, int pageSize, Func<IQueryable<TEntity>,
        IIncludableQueryable<TEntity, object?>>? includes = null, Expression<Func<TEntity, bool>>? filter = null,
        Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true, CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false);
}
