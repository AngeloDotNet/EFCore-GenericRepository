namespace ClassLibrary.EFCore.Extensions;

/// <summary>
/// Provides extension methods that configure the EF Core model for the library features.
/// </summary>
public static class ModelBuilderExtensions
{
    /// <summary>
    /// Adds a global query filter that hides the entities with <see cref="ISoftDelete.IsDeleted"/> set to <see langword="true"/>
    /// for every entity type implementing <see cref="ISoftDelete"/>. Call it at the end of <c>OnModelCreating</c>.
    /// </summary>
    /// <remarks>Use <see cref="IRepository{TEntity, TKey}.IncludingDeleted"/> or <c>IgnoreQueryFilters()</c> to read the deleted rows.
    /// Derived types inherit the filter of their root type. Entities that have a required relationship to a filtered entity
    /// may trigger EF Core warnings about query filters; mark the relationship as optional or add a matching filter if so.</remarks>
    /// <param name="modelBuilder">The model builder to configure.</param>
    /// <returns>The same <see cref="ModelBuilder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelBuilder"/> is <see langword="null"/>.</exception>
    public static ModelBuilder ApplySoftDeleteQueryFilter(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => t.BaseType is null && typeof(ISoftDelete).IsAssignableFrom(t.ClrType)).ToList())
        {
            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var isNotDeleted = Expression.Equal(Expression.Property(parameter, nameof(ISoftDelete.IsDeleted)), Expression.Constant(false));

            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(isNotDeleted, parameter));
        }

        return modelBuilder;
    }

    /// <summary>
    /// Configures <see cref="IConcurrencyAware.RowVersion"/> as a row version concurrency token for every entity type implementing
    /// <see cref="IConcurrencyAware"/>. Call it at the end of <c>OnModelCreating</c>.
    /// </summary>
    /// <remarks>The token is generated natively by SQL Server. Providers without a native row version (SQLite, in-memory) do not
    /// generate a new value on update: the application, a trigger or an interceptor must change it.</remarks>
    /// <param name="modelBuilder">The model builder to configure.</param>
    /// <returns>The same <see cref="ModelBuilder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modelBuilder"/> is <see langword="null"/>.</exception>
    public static ModelBuilder ApplyConcurrencyTokens(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => t.BaseType is null && typeof(IConcurrencyAware).IsAssignableFrom(t.ClrType)).ToList())
        {
            modelBuilder.Entity(entityType.ClrType).Property(nameof(IConcurrencyAware.RowVersion)).IsRowVersion();
        }

        return modelBuilder;
    }
}
