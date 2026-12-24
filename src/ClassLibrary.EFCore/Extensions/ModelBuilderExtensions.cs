namespace ClassLibrary.EFCore.Extensions;

/// <summary>
/// Provides extension methods that configure the EF Core model for the library features.
/// </summary>
public static class ModelBuilderExtensions
{
    /// <summary>
    /// The name of the soft delete query filter, to pass to <c>IgnoreQueryFilters</c> to read the deleted rows only.
    /// </summary>
    public const string SoftDeleteFilterName = "SoftDelete";

    /// <summary>
    /// The name given to a filter that was declared without one, so that it can live next to the soft delete filter.
    /// </summary>
    private const string EntityFilterName = "Entity";

    /// <summary>
    /// Adds a global query filter that hides the entities with <see cref="ISoftDelete.IsDeleted"/> set to <see langword="true"/>
    /// for every entity type implementing <see cref="ISoftDelete"/>. Call it at the end of <c>OnModelCreating</c>.
    /// </summary>
    /// <remarks>Use <see cref="IRepository{TEntity, TKey}.IncludingDeleted"/> or <c>IgnoreQueryFilters([SoftDeleteFilterName])</c> to read
    /// the deleted rows. A filter already declared without a name on the same entity is kept, under the name <c>Entity</c>;
    /// filters declared after this call must be named.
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

            var builder = modelBuilder.Entity(entityType.ClrType);
            var unnamed = entityType.GetDeclaredQueryFilters().FirstOrDefault(f => f.Key is null)?.Expression;

            // EF Core does not allow named and unnamed filters on the same entity
            if (unnamed is not null)
            {
                builder.HasQueryFilter((LambdaExpression?)null);
                builder.HasQueryFilter(EntityFilterName, unnamed);
            }

            builder.HasQueryFilter(SoftDeleteFilterName, Expression.Lambda(isNotDeleted, parameter));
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
