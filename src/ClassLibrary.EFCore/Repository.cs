namespace ClassLibrary.EFCore;

/// <summary>
/// Provides CRUD, query, batch and bulk operations for entities of type <typeparamref name="TEntity"/> using an Entity
/// Framework Core <see cref="DbContext"/>.
/// </summary>
/// <remarks>Read operations use no-tracking queries unless stated otherwise. Write operations save immediately unless
/// <see cref="RepositoryOptions.AutoSave"/> is disabled, in which case <see cref="IUnitOfWork"/> persists the changes.
/// Entities implementing <see cref="ISoftDelete"/> are logically deleted unless <see cref="RepositoryOptions.SoftDeleteEnabled"/> is disabled.
/// Entity Framework Core exceptions (<see cref="DbUpdateException"/>, <see cref="DbUpdateConcurrencyException"/>) are
/// propagated unchanged.</remarks>
/// <typeparam name="TEntity">The entity type managed by the repository; must implement <see cref="IEntity{TKey}"/>, be a reference type, and have
/// a parameterless constructor.</typeparam>
/// <typeparam name="TKey">The type of the entity identifier.</typeparam>
/// <param name="dbContext">The Entity Framework Core <see cref="DbContext"/> used to access the database; must not be <see langword="null"/>.</param>
/// <param name="options">Optional repository settings; defaults are used when <see langword="null"/>.</param>
/// <param name="timeProvider">The clock used to stamp logical deletions; <see cref="TimeProvider.System"/> when <see langword="null"/>.</param>
/// <param name="currentUserProvider">The optional source of the user recorded in <see cref="ISoftDelete.DeletedBy"/>.</param>
public class Repository<TEntity, TKey>(DbContext dbContext, RepositoryOptions? options = null, TimeProvider? timeProvider = null,
    ICurrentUserProvider? currentUserProvider = null) : IRepository<TEntity, TKey> where TEntity : class, IEntity<TKey>, new()
{
    private readonly RepositoryOptions? sourceOptions = options;
    private readonly ICurrentUserProvider? userProvider = currentUserProvider;
    private readonly bool autoSave = options?.AutoSave ?? true;
    private readonly bool softDeleteEnabled = options?.SoftDeleteEnabled ?? true;
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private bool includeDeleted;

    /// <summary>
    /// Gets the <see cref="DbContext" /> instance used by this repository.
    /// </summary>
    public DbContext DbContext { get; } = dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    /// <summary>
    /// Gets the entity set to query: logically deleted entities are included only on the view returned by <see cref="IncludingDeleted"/>.
    /// </summary>
    protected IQueryable<TEntity> Set => includeDeleted ? WithDeleted(DbContext.Set<TEntity>()) : DbContext.Set<TEntity>();

    /// <summary>
    /// Gets the repository options this instance was created with.
    /// </summary>
    protected RepositoryOptions? Options => sourceOptions;

    /// <summary>
    /// Gets the clock used to stamp logical deletions.
    /// </summary>
    protected TimeProvider Clock => clock;

    /// <summary>
    /// Gets the optional provider of the current user.
    /// </summary>
    protected ICurrentUserProvider? UserProvider => userProvider;

    private bool UsesSoftDelete => softDeleteEnabled && typeof(ISoftDelete).IsAssignableFrom(typeof(TEntity));

    /// <inheritdoc />
    public async Task<IReadOnlyList<TEntity>> GetAllAsync(Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true, CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false)
    {
        var query = BuildQuery(asTracking ? Set : Set.AsNoTracking(), includes, filter, orderBy, ascending, thenBy, thenByAscending);

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IQueryable<TEntity> Query(bool asTracking = false) => asTracking ? Set : Set.AsNoTracking();

    /// <inheritdoc />
    public async IAsyncEnumerable<TEntity> StreamAllAsync(Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(Set.AsNoTracking(), includes, filter, orderBy, ascending, thenBy, thenByAscending);

        await foreach (var entity in query.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return entity;
        }
    }

    /// <inheritdoc />
    public async Task<TEntity?> GetByIdAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        return await Set.AsNoTracking()
            .FirstOrDefaultAsync(ById(id), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>>? filter = null,
        Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null, bool asTracking = false,
        CancellationToken cancellationToken = default)
    {
        var set = Set;
        var query = BuildQuery(asTracking ? set : set.AsNoTracking(), includes, filter, null, true);

        return await query.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> AnyAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(Set.AsNoTracking(), null, filter, null, true);

        return await query.AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<int> CountAsync(Expression<Func<TEntity, bool>>? filter = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(Set.AsNoTracking(), null, filter, null, true);

        return await query.CountAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TEntity?> GetByIdAsync(TKey id, Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes,
        bool asTracking = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        var set = Set;
        var query = BuildQuery(asTracking ? set : set.AsNoTracking(), includes, ById(id), null, true);

        return await query.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TEntity>> GetByIdsAsync(IEnumerable<TKey> ids,
        Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var keys = ids.ToList();
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(TKey)],
            Captured(keys), Expression.Property(parameter, nameof(IEntity<TKey>.Id)));
        var filter = Expression.Lambda<Func<TEntity, bool>>(contains, parameter);

        var query = BuildQuery(Set.AsNoTracking(), includes, filter, null, true);

        return await query.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        return await Set.AsNoTracking().AnyAsync(ById(id), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TEntity?> GetByIdForUpdateAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (DbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("GetByIdForUpdateAsync requires an active transaction: the row lock is released when the transaction ends.");
        }

        var entityType = DbContext.Model.FindEntityType(typeof(TEntity))
            ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not part of the model.");
        var tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException($"{typeof(TEntity).Name} is not mapped to a table.");
        var schema = entityType.GetSchema();
        var key = entityType.FindPrimaryKey();

        if (key is null || key.Properties.Count != 1)
        {
            throw new InvalidOperationException($"{typeof(TEntity).Name} must have a single-column primary key.");
        }

        var sqlHelper = DbContext.GetService<ISqlGenerationHelper>();
        var keyColumn = key.Properties[0].GetColumnName(StoreObjectIdentifier.Table(tableName, schema))
            ?? throw new InvalidOperationException($"The key of {typeof(TEntity).Name} is not mapped to a column.");

        var sql = PessimisticLockSql.Build(DbContext.Database.ProviderName, sqlHelper.DelimitIdentifier(tableName, schema),
            sqlHelper.DelimitIdentifier(keyColumn), "{0}");

        IQueryable<TEntity> query = DbContext.Set<TEntity>().FromSqlRaw(sql, ToProviderValue(key.Properties[0], id!));

        if (includeDeleted)
        {
            query = WithDeleted(query);
        }

        return await ReadFreshAsync(query, id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Converts a key to the value stored in the database, applying the value converter of the property if it has one.
    /// </summary>
    internal static object ToProviderValue(IProperty property, object value)
        => property.GetTypeMapping().Converter?.ConvertToProvider(value) ?? value;

    /// <summary>
    /// Runs a tracking query for a single entity and returns the current database values. EF Core returns an already tracked
    /// instance unchanged, so that instance is reloaded, unless it has pending changes, which are kept.
    /// </summary>
    internal async Task<TEntity?> ReadFreshAsync(IQueryable<TEntity> query, TKey id, CancellationToken cancellationToken)
    {
        var tracked = FindTracked(id);
        var entity = await query.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        if (entity is not null && ReferenceEquals(entity, tracked))
        {
            var entry = DbContext.Entry(entity);

            if (entry.State == EntityState.Unchanged)
            {
                await entry.ReloadAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return entity;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TResult>> GetProjectedAsync<TResult>(Expression<Func<TEntity, TResult>> selector,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selector);

        var query = BuildQuery(Set.AsNoTracking(), null, filter, orderBy, ascending);

        return await query.Select(selector).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> AddOrUpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var set = DbContext.Set<TEntity>();

        var entry = DbContext.Entry(entity);

        // A pending insert stays an insert
        if (entry.State == EntityState.Added)
        {
            await SaveAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }

        // An unset generated key is always a new entity. Logically deleted rows still exist: they must be updated, not inserted again
        var exists = entry.IsKeySet
            && (FindTracked(entity.Id) is not null
                || await WithDeleted(set).AsNoTracking().AnyAsync(ById(entity.Id), cancellationToken).ConfigureAwait(false));

        if (exists)
        {
            set.Update(entity);
        }
        else
        {
            await set.AddAsync(entity, cancellationToken).ConfigureAwait(false);
        }

        await SaveAsync(cancellationToken).ConfigureAwait(false);

        return !exists;
    }

    /// <inheritdoc />
    public async Task CreateAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        await DbContext.Set<TEntity>().AddAsync(entity, cancellationToken).ConfigureAwait(false);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CreateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);

        await DbContext.Set<TEntity>().AddRangeAsync(entities, cancellationToken).ConfigureAwait(false);
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        DbContext.Set<TEntity>().Update(entity);

        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);

        DbContext.Set<TEntity>().UpdateRange(entities);

        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>Entities implementing <see cref="ISoftDelete"/> are logically deleted unless <see cref="RepositoryOptions.SoftDeleteEnabled"/> is disabled.</remarks>
    public async Task DeleteAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        RemoveOrMarkDeleted(entity);

        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>If an entity with the same key is already tracked it is used; otherwise a stub entity carrying only the key is used,
    /// avoiding a database round-trip. The row is loaded first when the entity type has a concurrency token (for example a row version),
    /// because a stub cannot know the current token, or has query filters besides soft delete, so that hidden rows are not touched. Entities implementing <see cref="ISoftDelete"/> are logically deleted
    /// unless <see cref="RepositoryOptions.SoftDeleteEnabled"/> is disabled.</remarks>
    public async Task DeleteByIdAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        await WriteByIdAsync(id, RemoveOrMarkDeleted, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DeleteRangeAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);

        foreach (var entity in entities)
        {
            RemoveOrMarkDeleted(entity);
        }

        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task HardDeleteAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);

        DbContext.Set<TEntity>().Remove(entity);

        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task HardDeleteByIdAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        await WriteByIdAsync(id, entity => DbContext.Set<TEntity>().Remove(entity), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RestoreAsync(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (!typeof(ISoftDelete).IsAssignableFrom(typeof(TEntity)))
        {
            throw new InvalidOperationException($"{typeof(TEntity).Name} does not implement {nameof(ISoftDelete)}.");
        }

        await WriteByIdAsync(id, entity =>
        {
            var soft = (ISoftDelete)entity;
            soft.IsDeleted = false;
            soft.DeletedAt = null;
            soft.DeletedBy = null;

            MarkSoftDeleteFieldsModified(entity);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IRepository<TEntity, TKey> IncludingDeleted() => CreateDeletedAwareView();

    /// <summary>
    /// Creates a repository over the same context whose queries also return logically deleted entities.
    /// Derived classes call it to get a view of their own type through <see cref="CreateView"/>.
    /// </summary>
    /// <returns>The new repository.</returns>
    protected Repository<TEntity, TKey> CreateDeletedAwareView()
    {
        var view = CreateView();
        view.includeDeleted = true;

        return view;
    }

    /// <summary>
    /// Creates a new instance of the same repository type over the same context and settings. Override it in derived classes
    /// so that views (see <see cref="IncludingDeleted"/>) keep the derived type.
    /// </summary>
    /// <returns>The new repository.</returns>
    protected virtual Repository<TEntity, TKey> CreateView() => new(DbContext, sourceOptions, clock, userProvider);

    /// <inheritdoc />
    public async Task<int> ExecuteUpdateAsync(Expression<Func<TEntity, bool>> filter, Action<UpdateSettersBuilder<TEntity>> setters,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(setters);

        return await Set.Where(filter).ExecuteUpdateAsync(setters, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>For entities implementing <see cref="ISoftDelete"/> (with soft delete enabled) the rows are logically deleted with a single
    /// UPDATE statement instead of being removed.</remarks>
    public async Task<int> ExecuteDeleteAsync(Expression<Func<TEntity, bool>> filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        if (UsesSoftDelete)
        {
            var now = (DateTimeOffset?)clock.GetUtcNow();
            var user = userProvider?.GetCurrentUser();

            return await Set.Where(filter).ExecuteUpdateAsync(s => s
                .SetProperty(Property<bool>(nameof(ISoftDelete.IsDeleted)), true)
                .SetProperty(Property<DateTimeOffset?>(nameof(ISoftDelete.DeletedAt)), now)
                .SetProperty(Property<string?>(nameof(ISoftDelete.DeletedBy)), user), cancellationToken).ConfigureAwait(false);
        }

        return await Set.Where(filter).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<PaginatedResult<TEntity>> GetPagedAsync(int pageNumber, int pageSize, Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true, CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false)
        => GetAllPagingAsync(pageNumber, pageSize, includes, filter, orderBy, ascending, cancellationToken, thenBy, thenByAscending, asTracking);

    /// <inheritdoc />
    public async Task<PaginatedResult<TEntity>> GetAllPagingAsync(int pageNumber, int pageSize, Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes = null,
        Expression<Func<TEntity, bool>>? filter = null, Expression<Func<TEntity, object>>? orderBy = null, bool ascending = true, CancellationToken cancellationToken = default,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true, bool asTracking = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var skip = (long)(pageNumber - 1) * pageSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, int.MaxValue, nameof(pageNumber));

        var set = asTracking ? Set : Set.AsNoTracking();

        // Count without includes/ordering to keep the query cheap
        var totalItems = await BuildQuery(set, null, filter, null, true).CountAsync(cancellationToken).ConfigureAwait(false);

        var query = BuildQuery(set, includes, filter, orderBy, ascending, thenBy, thenByAscending);

        // Paging needs a deterministic order, otherwise pages may overlap or skip rows
        if (orderBy is null)
        {
            query = ascending ? query.OrderBy(e => e.Id) : query.OrderByDescending(e => e.Id);
        }

        var items = await query
            .Skip((int)skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new PaginatedResult<TEntity>
        {
            CurrentPage = pageNumber,
            PageSize = pageSize,
            TotalItems = totalItems,
            Items = items
        };
    }

    private static IQueryable<TEntity> BuildQuery(IQueryable<TEntity> query, Func<IQueryable<TEntity>, IIncludableQueryable<TEntity, object?>>? includes,
        Expression<Func<TEntity, bool>>? filter, Expression<Func<TEntity, object>>? orderBy, bool ascending,
        Expression<Func<TEntity, object>>? thenBy = null, bool thenByAscending = true)
    {
        if (thenBy is not null && orderBy is null)
        {
            throw new ArgumentException("A secondary ordering requires a primary ordering.", nameof(thenBy));
        }

        if (includes is not null)
        {
            query = includes(query);
        }

        if (filter is not null)
        {
            query = query.Where(filter);
        }

        if (orderBy is not null)
        {
            query = ascending ? query.OrderBy(orderBy) : query.OrderByDescending(orderBy);

            if (thenBy is not null)
            {
                var ordered = (IOrderedQueryable<TEntity>)query;
                query = thenByAscending ? ordered.ThenBy(thenBy) : ordered.ThenByDescending(thenBy);
            }
        }

        return query;
    }

    private static Expression<Func<TEntity, bool>> ById(TKey id)
    {
        var parameter = Expression.Parameter(typeof(TEntity), "e");
        var body = Expression.Equal(Expression.Property(parameter, nameof(IEntity<TKey>.Id)), Captured(id));

        return Expression.Lambda<Func<TEntity, bool>>(body, parameter);
    }

    private static Expression<Func<TEntity, TProperty>> Property<TProperty>(string name)
    {
        var parameter = Expression.Parameter(typeof(TEntity), "e");

        return Expression.Lambda<Func<TEntity, TProperty>>(Expression.Property(parameter, name), parameter);
    }

    /// <summary>
    /// Wraps a value so that EF Core sends it as a query parameter, as it does for a captured variable, instead of a literal.
    /// </summary>
    private static MemberExpression Captured<TValue>(TValue value)
        => Expression.Field(Expression.Constant(new StrongBox<TValue>(value)), nameof(StrongBox<TValue>.Value));

    /// <summary>
    /// Ignores the soft delete filter only: any other query filter (for example tenant isolation) stays in force.
    /// </summary>
    private static IQueryable<TEntity> WithDeleted(IQueryable<TEntity> query)
        => query.IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName]);

    private bool HasOtherQueryFilters()
        => DbContext.Model.FindEntityType(typeof(TEntity))?.GetRootType().GetDeclaredQueryFilters()
            .Any(f => f.Key != ModelBuilderExtensions.SoftDeleteFilterName) ?? false;

    private TEntity? FindTracked(TKey id)
        => DbContext.Set<TEntity>().Local.FirstOrDefault(e => EqualityComparer<TKey>.Default.Equals(e.Id, id));

    /// <summary>
    /// Applies a write to the entity with the given key and saves it. The tracked instance is used if there is one. Otherwise a
    /// stub carrying only the key avoids a database round-trip, and is detached afterwards so it is never read as a real entity.
    /// The row is loaded instead when a stub cannot work: the change stays pending (no auto save), the entity has a concurrency
    /// token (the stub cannot know it), it has query filters besides soft delete (a stub would bypass them, for example tenant
    /// isolation), or the key has its default value (EF Core would treat the stub as a new entity).
    /// </summary>
    /// <exception cref="DbUpdateConcurrencyException">No row with the given key exists.</exception>
    private async Task WriteByIdAsync(TKey id, Action<TEntity> change, CancellationToken cancellationToken)
    {
        var entity = FindTracked(id);
        var isStub = false;

        if (entity is null)
        {
            var hasConcurrencyToken = DbContext.Model.FindEntityType(typeof(TEntity))?.GetProperties().Any(p => p.IsConcurrencyToken) ?? false;
            isStub = autoSave && !hasConcurrencyToken && !HasOtherQueryFilters() && !EqualityComparer<TKey>.Default.Equals(id, default);

            entity = isStub
                ? new TEntity { Id = id }
                : await WithDeleted(DbContext.Set<TEntity>()).FirstOrDefaultAsync(ById(id), cancellationToken).ConfigureAwait(false)
                    ?? throw new DbUpdateConcurrencyException($"No {typeof(TEntity).Name} with id '{id}' exists.");
        }

        try
        {
            change(entity);

            await SaveAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (isStub)
            {
                DbContext.Entry(entity).State = EntityState.Detached;
            }
        }
    }

    /// <summary>
    /// Logically deletes the entity when its type supports it and soft delete is enabled; otherwise removes it physically.
    /// </summary>
    private void RemoveOrMarkDeleted(TEntity entity)
    {
        if (!UsesSoftDelete || DbContext.Entry(entity).State == EntityState.Added)
        {
            // An entity that was never persisted has nothing to soft delete
            DbContext.Set<TEntity>().Remove(entity);

            return;
        }

        var soft = (ISoftDelete)entity;
        soft.IsDeleted = true;
        soft.DeletedAt = clock.GetUtcNow();
        soft.DeletedBy = userProvider?.GetCurrentUser();

        MarkSoftDeleteFieldsModified(entity);
    }

    /// <summary>
    /// Attaches the entity if needed and flags only the soft delete columns as modified, so no other column is written.
    /// </summary>
    private void MarkSoftDeleteFieldsModified(TEntity entity)
    {
        var entry = DbContext.Entry(entity);

        if (entry.State == EntityState.Detached)
        {
            DbContext.Set<TEntity>().Attach(entity);
        }

        entry.Property(nameof(ISoftDelete.IsDeleted)).IsModified = true;
        entry.Property(nameof(ISoftDelete.DeletedAt)).IsModified = true;
        entry.Property(nameof(ISoftDelete.DeletedBy)).IsModified = true;
    }

    private Task SaveAsync(CancellationToken cancellationToken)
        => autoSave ? DbContext.SaveChangesAsync(cancellationToken) : Task.CompletedTask;
}
