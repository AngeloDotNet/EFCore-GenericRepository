using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the optimistic concurrency support. SQLite has no native row version, so the "other writer" is simulated by changing the stored token with raw SQL.
/// </summary>
public class ConcurrencyTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public ConcurrencyTests() => connection.Open();

    public void Dispose()
    {
        connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private ConcurrencyDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ConcurrencyDbContext>().UseSqlite(connection).Options;
        var dbContext = new ConcurrencyDbContext(options);

        if (dbContext.Database.EnsureCreated())
        {
            dbContext.Database.ExecuteSqlRaw("INSERT INTO Items (Id, Name, RowVersion) VALUES (1, 'original', X'01')");
        }

        return dbContext;
    }

    private static void SimulateOtherWriter(ConcurrencyDbContext dbContext)
        => dbContext.Database.ExecuteSqlRaw("UPDATE Items SET Name = 'other', RowVersion = X'02' WHERE Id = 1");

    [Fact]
    public void ApplyConcurrencyTokens_ConfiguresRowVersionAsConcurrencyToken()
    {
        using var dbContext = CreateContext();

        var property = dbContext.Model.FindEntityType(typeof(ConcurrentItem))!.FindProperty(nameof(IConcurrencyAware.RowVersion))!;

        Assert.True(property.IsConcurrencyToken);
    }

    [Fact]
    public async Task UpdateAsync_WithStaleRowVersion_ThrowsDbUpdateConcurrencyException()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);
        var stale = (await repository.GetByIdAsync(1, Ct))!;

        SimulateOtherWriter(dbContext);
        stale.Name = "mine";

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.UpdateAsync(stale, Ct));
    }

    [Fact]
    public async Task DeleteAsync_WithStaleRowVersion_ThrowsDbUpdateConcurrencyException()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);
        var stale = (await repository.GetByIdAsync(1, Ct))!;

        SimulateOtherWriter(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.DeleteAsync(stale, Ct));
    }

    [Fact]
    public async Task UpdateAsync_WithCurrentRowVersion_Succeeds()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);
        var current = (await repository.GetByIdAsync(1, Ct))!;
        current.Name = "mine";

        await repository.UpdateAsync(current, Ct);

        Assert.Equal("mine", (await dbContext.Items.AsNoTracking().SingleAsync(Ct)).Name);
    }

    [Fact]
    public async Task DeleteByIdAsync_EntityWithConcurrencyToken_LoadsTheRowInsteadOfUsingAStub()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);

        await repository.DeleteByIdAsync(1, Ct);

        Assert.Equal(0, await dbContext.Items.AsNoTracking().CountAsync(Ct));
    }

    [Fact]
    public async Task DeleteByIdAndHardDeleteByIdAsync_EntityWithConcurrencyToken_MissingRow_ThrowDbUpdateConcurrencyException()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.DeleteByIdAsync(99, Ct));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.HardDeleteByIdAsync(99, Ct));
    }

    [Fact]
    public async Task ConflictCanBeResolvedByReloadingAndRetrying()
    {
        using var dbContext = CreateContext();
        var repository = new Repository<ConcurrentItem, int>(dbContext);
        var stale = (await repository.GetByIdAsync(1, Ct))!;
        SimulateOtherWriter(dbContext);
        stale.Name = "mine";

        var exception = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.UpdateAsync(stale, Ct));
        dbContext.ChangeTracker.Clear();

        var fresh = (await repository.GetByIdAsync(1, Ct))!;
        fresh.Name = "merged";
        await repository.UpdateAsync(fresh, Ct);

        Assert.NotEmpty(exception.Entries);
        Assert.Equal("merged", (await dbContext.Items.AsNoTracking().SingleAsync(Ct)).Name);
    }
}

public class ConcurrentItem : IEntity<int>, IConcurrencyAware
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public byte[] RowVersion { get; set; } = [];
}

public class ConcurrencyDbContext(DbContextOptions<ConcurrencyDbContext> options) : DbContext(options)
{
    public DbSet<ConcurrentItem> Items { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ApplyConcurrencyTokens();
}
