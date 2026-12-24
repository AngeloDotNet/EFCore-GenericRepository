using ClassLibrary.EFCore.Interceptors;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Creates a dedicated, uniquely named SQL Server database for a test class and drops it when the class is done.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private string? connectionString;

    public static DateTimeOffset Now { get; } = new(2026, 5, 1, 9, 30, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        if (!IntegrationSettings.IsConfigured)
        {
            return;
        }

        var builder = new SqlConnectionStringBuilder(IntegrationSettings.ConnectionString)
        {
            InitialCatalog = $"EFCoreGenericRepository_IT_{Guid.NewGuid():N}",
            Pooling = false
        };

        connectionString = builder.ConnectionString;

        await using var dbContext = CreateContext();
        await dbContext.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (connectionString is null)
        {
            return;
        }

        await using var dbContext = CreateContext();
        await dbContext.Database.EnsureDeletedAsync();
    }

    /// <summary>
    /// Creates a new context (a new connection) on the test database, with the audit interceptor enabled.
    /// </summary>
    public IntegrationDbContext CreateContext(string? user = "tester")
    {
        var options = new DbContextOptionsBuilder<IntegrationDbContext>()
            .UseSqlServer(connectionString!)
            .AddInterceptors(new AuditSaveChangesInterceptor(new FixedTimeProvider(Now), new FixedUser(user)))
            .Options;

        return new IntegrationDbContext(options);
    }

    /// <summary>
    /// Empties every table so each test starts from a known state.
    /// </summary>
    public async Task ResetAsync()
    {
        await using var dbContext = CreateContext();
        await dbContext.Employees.IgnoreQueryFilters().ExecuteDeleteAsync();
        await dbContext.Departments.IgnoreQueryFilters().ExecuteDeleteAsync();
        await dbContext.Accounts.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    public Repository<TEntity, int> CreateRepository<TEntity>(IntegrationDbContext dbContext, RepositoryOptions? options = null, string? user = "tester")
        where TEntity : class, IEntity<int>, new()
        => new(dbContext, options, new FixedTimeProvider(Now), new FixedUser(user));

    public SpecificationRepository<TEntity, int> CreateSpecificationRepository<TEntity>(IntegrationDbContext dbContext)
        where TEntity : class, IEntity<int>, new()
        => new(dbContext, null, new FixedTimeProvider(Now), new FixedUser("tester"));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedUser(string? user) : ICurrentUserProvider
    {
        public string? GetCurrentUser() => user;
    }
}
