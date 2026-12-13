using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ClassLibrary.EFCore.Interceptors;

namespace ClassLibrary.EFCore.DependencyInjection;

/// <summary>
/// Provides extension methods for registering the generic repository services with an <see cref="IServiceCollection"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IRepository{TEntity, TKey}"/> and <see cref="IUnitOfWork"/> on top of an already registered
    /// <typeparamref name="TDbContext"/> (for example through <c>AddDbContext</c>). The repositories resolve the very same
    /// <typeparamref name="TDbContext"/> instance of the current scope.
    /// </summary>
    /// <typeparam name="TDbContext">The type of the DbContext used by the repositories.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <param name="configure">An optional action that configures <see cref="RepositoryOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddGenericRepository<TDbContext>(this IServiceCollection services, Action<RepositoryOptions>? configure = null)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new RepositoryOptions();
        configure?.Invoke(options);

        services.TryAddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<DbContext>(sp => sp.GetRequiredService<TDbContext>());
        services.AddScoped(typeof(IRepository<,>), typeof(Repository<,>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }

    /// <summary>
    /// Registers <typeparamref name="TDbContext"/> with the supplied options and then adds the generic repository services.
    /// </summary>
    /// <typeparam name="TDbContext">The type of the DbContext used by the repositories.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <param name="optionsAction">An action that configures the <see cref="DbContextOptionsBuilder"/> (provider, connection string, ...).</param>
    /// <param name="configure">An optional action that configures <see cref="RepositoryOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="optionsAction"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddGenericRepository<TDbContext>(this IServiceCollection services, Action<DbContextOptionsBuilder> optionsAction,
        Action<RepositoryOptions>? configure = null) where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsAction);

        services.AddDbContext<TDbContext>(optionsAction);

        return services.AddGenericRepository<TDbContext>(configure);
    }

    /// <summary>
    /// Opts in to the specification pattern by registering <see cref="ISpecificationRepository{TEntity, TKey}"/>. It is not part of
    /// <c>AddGenericRepository</c>: call it only if you want to inject <see cref="ISpecificationRepository{TEntity, TKey}"/>.
    /// Call <c>AddGenericRepository</c> as well, because the repository needs the registered <see cref="DbContext"/>.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSpecificationSupport(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped(typeof(ISpecificationRepository<,>), typeof(SpecificationRepository<,>));

        return services;
    }

    /// <summary>
    /// Registers the services needed by <see cref="AuditSaveChangesInterceptor"/>: <see cref="TimeProvider.System"/> (unless a
    /// <see cref="TimeProvider"/> is already registered) and the interceptor itself. Register an <see cref="ICurrentUserProvider"/>
    /// to record the user; it is optional. Then enable the interceptor with <see cref="UseAuditing(DbContextOptionsBuilder, IServiceProvider)"/>.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddAuditing(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<AuditSaveChangesInterceptor>();

        return services;
    }

    /// <summary>
    /// Adds <see cref="AuditSaveChangesInterceptor"/> to the context options. Call it inside the <c>AddDbContext</c> overload that receives
    /// the <see cref="IServiceProvider"/>, after <see cref="AddAuditing(IServiceCollection)"/>.
    /// </summary>
    /// <param name="optionsBuilder">The options builder to configure.</param>
    /// <param name="serviceProvider">The provider used to resolve the interceptor.</param>
    /// <returns>The same <see cref="DbContextOptionsBuilder"/> instance so that additional calls can be chained.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="optionsBuilder"/> or <paramref name="serviceProvider"/> is <see langword="null"/>.</exception>
    public static DbContextOptionsBuilder UseAuditing(this DbContextOptionsBuilder optionsBuilder, IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return optionsBuilder.AddInterceptors(serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>());
    }

    /// <summary>
    /// Registers the generic repository services.
    /// </summary>
    /// <typeparam name="TDbContext">The type of the DbContext used by the repositories.</typeparam>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the services to.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance so that additional calls can be chained.</returns>
    [Obsolete("Use AddGenericRepository<TDbContext>() instead.")]
    public static IServiceCollection AddRepositoryRegistration<TDbContext>(this IServiceCollection services) where TDbContext : DbContext
        => services.AddGenericRepository<TDbContext>();
}
