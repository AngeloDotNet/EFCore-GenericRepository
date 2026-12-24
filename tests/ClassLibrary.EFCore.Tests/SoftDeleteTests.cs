using ClassLibrary.EFCore.DependencyInjection;
using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interceptors;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies logical deletion, restore, hard delete and the query filter, on a relational (SQLite) database.
/// </summary>
public class SoftDeleteTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedUser(string? user) : ICurrentUserProvider
    {
        public string? GetCurrentUser() => user;
    }

    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public SoftDeleteTests() => connection.Open();

    public void Dispose()
    {
        connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private SoftDbContext CreateContext(params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<SoftDbContext>().UseSqlite(connection).AddInterceptors(interceptors).Options;
        var dbContext = new SoftDbContext(options);
        dbContext.Database.EnsureCreated();

        if (!dbContext.Items.IgnoreQueryFilters().Any())
        {
            dbContext.Items.AddRange(Enumerable.Range(1, 5).Select(i => new SoftItem { Id = i, Name = $"item{i}" }));
            dbContext.Plain.Add(new PlainItem { Id = 1 });
            dbContext.SaveChanges();
            dbContext.ChangeTracker.Clear();
        }

        return dbContext;
    }

    private static Repository<SoftItem, int> CreateRepository(SoftDbContext dbContext, string? user = "alice", RepositoryOptions? options = null)
        => new(dbContext, options, new FixedTimeProvider(Now), new FixedUser(user));

    [Fact]
    public async Task DeleteAsync_MarksEntityAsDeleted_AndHidesItFromQueries()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        var entity = (await repository.GetByIdAsync(2, Ct))!;

        await repository.DeleteAsync(entity, Ct);

        Assert.Null(await repository.GetByIdAsync(2, Ct));
        Assert.Equal(4, await repository.CountAsync(cancellationToken: Ct));

        var row = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == 2, Ct);

        Assert.True(row.IsDeleted);
        Assert.Equal(Now, row.DeletedAt);
        Assert.Equal("alice", row.DeletedBy);
        Assert.Equal("item2", row.Name);
    }

    [Fact]
    public async Task DeleteByIdAsync_UsesStubAndOnlyWritesSoftDeleteColumns()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);

        await repository.DeleteByIdAsync(3, Ct);

        var row = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == 3, Ct);

        Assert.True(row.IsDeleted);
        Assert.Equal("item3", row.Name); // the stub did not overwrite the other columns
    }

    [Fact]
    public async Task DeleteByIdAsync_MissingRow_PropagatesConcurrencyException()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.DeleteByIdAsync(999, Ct));
    }

    [Fact]
    public async Task DeleteRangeAsync_SoftDeletesAllEntities()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        var items = await repository.GetAllAsync(filter: i => i.Id <= 2, cancellationToken: Ct);

        await repository.DeleteRangeAsync(items, Ct);

        Assert.Equal(3, await repository.CountAsync(cancellationToken: Ct));
        Assert.Equal(5, await repository.IncludingDeleted().CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task UserIsOptional_NullUser_LeavesDeletedByNull()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext, user: null);

        await repository.DeleteByIdAsync(1, Ct);

        var row = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == 1, Ct);

        Assert.True(row.IsDeleted);
        Assert.Null(row.DeletedBy);
    }

    [Fact]
    public async Task IncludingDeleted_ReturnsDeletedEntities_WhileDefaultViewDoesNot()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        await repository.DeleteByIdAsync(4, Ct);

        var all = repository.IncludingDeleted();

        Assert.Equal(5, (await all.GetAllAsync(cancellationToken: Ct)).Count);
        Assert.NotNull(await all.GetByIdAsync(4, Ct));
        Assert.True(await all.ExistsAsync(4, Ct));
        Assert.False(await repository.ExistsAsync(4, Ct));
        Assert.Equal(5, (await all.GetAllPagingAsync(1, 10, cancellationToken: Ct)).TotalItems);
        Assert.Equal(4, (await repository.GetAllPagingAsync(1, 10, cancellationToken: Ct)).TotalItems);
    }

    [Fact]
    public async Task RestoreAsync_ClearsDeletionData()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        await repository.DeleteByIdAsync(2, Ct);
        dbContext.ChangeTracker.Clear();

        await repository.RestoreAsync(2, Ct);

        var restored = await repository.GetByIdAsync(2, Ct);

        Assert.NotNull(restored);
        Assert.False(restored.IsDeleted);
        Assert.Null(restored.DeletedAt);
        Assert.Null(restored.DeletedBy);
        Assert.Equal("item2", restored.Name);
    }

    [Fact]
    public async Task RestoreAsync_EntityWithoutSoftDelete_Throws()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<PlainItem, int>(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.RestoreAsync(1, Ct));
    }

    [Fact]
    public async Task HardDeleteAsync_RemovesRowPhysically()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        var entity = (await repository.GetByIdAsync(1, Ct))!;

        await repository.HardDeleteAsync(entity, Ct);
        await repository.HardDeleteByIdAsync(2, Ct);

        Assert.Equal(3, await dbContext.Items.IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task SoftDeleteDisabled_DeletesPhysically()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext, options: new RepositoryOptions { SoftDeleteEnabled = false });

        await repository.DeleteByIdAsync(1, Ct);
        await repository.ExecuteDeleteAsync(i => i.Id == 2, Ct);

        Assert.Equal(3, await dbContext.Items.IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task EntityWithoutISoftDelete_IsAlwaysDeletedPhysically()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<PlainItem, int>(dbContext);

        await repository.DeleteByIdAsync(1, Ct);

        Assert.Equal(0, await dbContext.Plain.CountAsync(Ct));
    }

    [Fact]
    public async Task ExecuteDeleteAsync_BecomesAnUpdateForSoftDeleteEntities()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);

        var affected = await repository.ExecuteDeleteAsync(i => i.Id > 3, Ct);

        Assert.Equal(2, affected);
        Assert.Equal(3, await repository.CountAsync(cancellationToken: Ct));

        var rows = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().Where(i => i.Id > 3).ToListAsync(Ct);

        Assert.All(rows, r =>
        {
            Assert.True(r.IsDeleted);
            Assert.Equal(Now, r.DeletedAt);
            Assert.Equal("alice", r.DeletedBy);
        });
    }

    [Fact]
    public async Task DeletingAnEntityThatWasNeverSaved_RemovesItWithoutWritingARow()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext, options: new RepositoryOptions { AutoSave = false });
        var item = new SoftItem { Id = 50, Name = "temp" };

        await repository.CreateAsync(item, Ct);
        await repository.DeleteAsync(item, Ct);
        await dbContext.SaveChangesAsync(Ct);

        Assert.False(await dbContext.Items.IgnoreQueryFilters().AnyAsync(i => i.Id == 50, Ct));
    }

    [Fact]
    public async Task AddOrUpdateAsync_OnLogicallyDeletedRow_UpdatesInsteadOfInserting()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        await repository.DeleteByIdAsync(5, Ct);
        dbContext.ChangeTracker.Clear();

        var created = await repository.AddOrUpdateAsync(new SoftItem { Id = 5, Name = "revived", IsDeleted = false }, Ct);

        Assert.False(created);
        Assert.Equal("revived", (await repository.GetByIdAsync(5, Ct))!.Name);
    }

    [Fact]
    public async Task SoftDelete_WithAudit_StampsUpdateFields()
    {
        var interceptor = new AuditSaveChangesInterceptor(new FixedTimeProvider(Now), new FixedUser("auditor"));
        using var dbContext = CreateContext(interceptor);
        var repository = CreateRepository(dbContext);

        await repository.DeleteByIdAsync(1, Ct);

        var row = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(i => i.Id == 1, Ct);

        Assert.True(row.IsDeleted);
        Assert.Equal(Now, row.UpdatedAt);
        Assert.Equal("auditor", row.UpdatedBy);
    }

    [Fact]
    public async Task DependencyInjection_AppliesSoftDeleteOptionsAndSharedServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now));
        services.AddScoped<ICurrentUserProvider>(_ => new FixedUser("di-user"));
        services.AddDbContext<SoftDbContext>(o => o.UseSqlite(connection));
        services.AddGenericRepository<SoftDbContext>(configure: o => o.SoftDeleteEnabled = true);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SoftDbContext>();
        await dbContext.Database.EnsureCreatedAsync(Ct);
        dbContext.Items.Add(new SoftItem { Id = 1, Name = "x" });
        await dbContext.SaveChangesAsync(Ct);
        dbContext.ChangeTracker.Clear();

        var repository = scope.ServiceProvider.GetRequiredService<IRepository<SoftItem, int>>();
        await repository.DeleteByIdAsync(1, Ct);

        var row = await dbContext.Items.IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct);

        Assert.True(row.IsDeleted);
        Assert.Equal(Now, row.DeletedAt);
        Assert.Equal("di-user", row.DeletedBy);
    }
}

public class SoftItem : IEntity<int>, ISoftDelete, IAuditable
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public class PlainItem : IEntity<int>
{
    public int Id { get; set; }
}

public class SoftDbContext(DbContextOptions<SoftDbContext> options) : DbContext(options)
{
    public DbSet<SoftItem> Items { get; set; }
    public DbSet<PlainItem> Plain { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplySoftDeleteQueryFilter();
}
