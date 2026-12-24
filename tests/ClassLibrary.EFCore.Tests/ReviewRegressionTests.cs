using System.Data.Common;
using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Regression tests for the defects found by the code review of version 1.1.
/// </summary>
public sealed class ReviewRegressionTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public ReviewRegressionTests()
    {
        connection.Open();

        using var dbContext = CreateContext();
        dbContext.Database.EnsureCreated();
        dbContext.Documents.AddRange(
            new Document { Id = 1, TenantId = 1, Name = "one" },
            new Document { Id = 2, TenantId = 1, Name = "two" },
            new Document { Id = 3, TenantId = 2, Name = "other tenant" });
        dbContext.SaveChanges();
    }

    public void Dispose() => connection.Dispose();

    private ReviewDbContext CreateContext(bool retry = false, params IInterceptor[] interceptors)
    {
        var builder = new DbContextOptionsBuilder<ReviewDbContext>().AddInterceptors(interceptors);
        builder.UseSqlite(connection, sqlite =>
        {
            if (retry)
            {
                sqlite.ExecutionStrategy(dependencies => new RetryTransientStrategy(dependencies));
            }
        });

        return new ReviewDbContext(builder.Options);
    }

    private UnfilteredDbContext CreateUnfilteredContext()
        => new(new DbContextOptionsBuilder<ReviewDbContext>().UseSqlite(connection).Options);

    private static Repository<Document, int> CreateRepository(ReviewDbContext dbContext, bool autoSave = true)
        => new(dbContext, new RepositoryOptions { AutoSave = autoSave });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RestoreAndDelete_WithDefaultKey_FailWithoutInsertingARow(bool restore)
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => restore ? repository.RestoreAsync(0, Ct) : repository.DeleteByIdAsync(0, Ct));

        Assert.Equal(3, await dbContext.Documents.IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task HardDeleteByIdAsync_WithDefaultKey_Fails()
    {
        using var dbContext = CreateContext();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => CreateRepository(dbContext).HardDeleteByIdAsync(0, Ct));
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("hardDelete")]
    [InlineData("restore")]
    public async Task WriteById_OnARowHiddenByAnotherFilter_FailsAndLeavesItUnchanged(string operation)
    {
        using var dbContext = CreateContext();
        await dbContext.Documents.IgnoreQueryFilters().Where(d => d.Id == 3)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.IsDeleted, operation == "restore"), Ct);
        var repository = CreateRepository(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => operation switch
        {
            "delete" => repository.DeleteByIdAsync(3, Ct),
            "hardDelete" => repository.HardDeleteByIdAsync(3, Ct),
            _ => repository.RestoreAsync(3, Ct)
        });

        var row = await dbContext.Documents.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == 3, Ct);

        Assert.Equal(operation == "restore", row.IsDeleted);
    }

    [Fact]
    public async Task ApplySoftDeleteQueryFilter_KeepsTheExistingFilter()
    {
        using var dbContext = CreateContext();

        var all = await CreateRepository(dbContext).GetAllAsync(cancellationToken: Ct);

        Assert.Equal([1, 2], all.Select(d => d.Id).Order());
    }

    [Fact]
    public async Task IncludingDeleted_IgnoresOnlyTheSoftDeleteFilter()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        await repository.DeleteByIdAsync(2, Ct);

        var all = await repository.IncludingDeleted().GetAllAsync(cancellationToken: Ct);
        var deleted = await repository.IncludingDeleted().ExecuteDeleteAsync(d => d.Id > 0, Ct);

        Assert.Equal([1, 2], all.Select(d => d.Id).Order());
        Assert.Equal(2, deleted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteById_DoesNotLeaveAnEmptyEntityTracked(bool autoSave)
    {
        using var dbContext = CreateUnfilteredContext();
        var repository = CreateRepository(dbContext, autoSave);

        await repository.RestoreAsync(2, Ct);

        var entity = await repository.GetByIdAsync(2, null, asTracking: true, Ct);

        Assert.Equal("two", entity!.Name);
    }

    [Fact]
    public async Task RestoreAsync_MissingRow_DoesNotPoisonLaterSaves()
    {
        using var dbContext = CreateUnfilteredContext();
        var repository = CreateRepository(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.RestoreAsync(99, Ct));

        await repository.CreateAsync(new Document { TenantId = 1, Name = "new" }, Ct);
    }

    [Fact]
    public async Task AddOrUpdateAsync_WithoutAutoSave_ReportsPendingInsertsAsCreated()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext, autoSave: false);
        var explicitKey = new Document { Id = 50, TenantId = 1, Name = "explicit" };

        Assert.True(await repository.AddOrUpdateAsync(new Document { TenantId = 1, Name = "first" }, Ct));
        Assert.True(await repository.AddOrUpdateAsync(new Document { TenantId = 1, Name = "second" }, Ct));
        await repository.CreateAsync(explicitKey, Ct);
        Assert.True(await repository.AddOrUpdateAsync(explicitKey, Ct));

        Assert.Equal(3, await dbContext.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task KeyLookups_SendTheKeyAsAParameter()
    {
        var commands = new CommandRecorder();
        using var dbContext = CreateContext(interceptors: commands);
        var repository = CreateRepository(dbContext);

        await repository.GetByIdAsync(1, Ct);
        await repository.GetByIdsAsync([1, 2], cancellationToken: Ct);

        Assert.All(commands.ParameterCounts, count => Assert.True(count > 0));
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_Retry_StartsFromTheDatabaseValues()
    {
        using var dbContext = CreateContext(retry: true);
        var unitOfWork = new UnitOfWork(dbContext);
        var attempts = 0;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var document = await dbContext.Documents.SingleAsync(d => d.Id == 1, ct);
            document.Balance += 10;
            await dbContext.SaveChangesAsync(ct);

            if (++attempts == 1)
            {
                throw new TransientException();
            }
        }, Ct);

        var balance = await dbContext.Documents.AsNoTracking().Where(d => d.Id == 1).Select(d => d.Balance).SingleAsync(Ct);

        Assert.Equal(10, balance);
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_WithRetriesAndPendingChanges_Throws()
    {
        using var dbContext = CreateContext(retry: true);
        dbContext.Documents.Add(new Document { TenantId = 1, Name = "staged" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new UnitOfWork(dbContext).ExecuteInTransactionAsync(_ => Task.CompletedTask, Ct));
    }

    [Fact]
    public void TotalPages_DoesNotOverflow()
    {
        var page = new PaginatedResult<int> { TotalItems = 5, PageSize = int.MaxValue, CurrentPage = 1 };

        Assert.Equal(1, page.TotalPages);
    }

    [Fact]
    public async Task ReadFreshAsync_ReloadsAnAlreadyTrackedEntity()
    {
        using var dbContext = CreateContext();
        var repository = CreateRepository(dbContext);
        var tracked = await dbContext.Documents.SingleAsync(d => d.Id == 1, Ct);
        await dbContext.Documents.Where(d => d.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(d => d.Balance, 7), Ct);

        var fresh = await repository.ReadFreshAsync(dbContext.Documents.Where(d => d.Id == 1), 1, Ct);

        Assert.Same(tracked, fresh);
        Assert.Equal(7, fresh!.Balance);
    }

    [Fact]
    public async Task ReadFreshAsync_KeepsPendingChanges()
    {
        using var dbContext = CreateContext();
        var tracked = await dbContext.Documents.SingleAsync(d => d.Id == 1, Ct);
        tracked.Name = "pending";

        var fresh = await CreateRepository(dbContext).ReadFreshAsync(dbContext.Documents.Where(d => d.Id == 1), 1, Ct);

        Assert.Equal("pending", fresh!.Name);
    }

    [Fact]
    public void ToProviderValue_AppliesTheKeyConverter()
    {
        var options = new DbContextOptionsBuilder<ConvertedKeyDbContext>().UseSqlite(connection).Options;
        using var dbContext = new ConvertedKeyDbContext(options);
        var key = dbContext.Model.FindEntityType(typeof(Order))!.FindPrimaryKey()!.Properties[0];

        Assert.Equal(5, Repository<Order, OrderId>.ToProviderValue(key, new OrderId(5)));
    }

    private readonly record struct OrderId(int Value);

    private sealed class Order : IEntity<OrderId>
    {
        public OrderId Id { get; set; }
    }

    private sealed class ConvertedKeyDbContext(DbContextOptions<ConvertedKeyDbContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => modelBuilder.Entity<Order>().Property(o => o.Id).HasConversion(id => id.Value, value => new OrderId(value));
    }

    private sealed class Document : IEntity<int>, ISoftDelete
    {
        public int Id { get; set; }
        public int TenantId { get; set; }
        public string Name { get; set; } = null!;
        public int Balance { get; set; }
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public string? DeletedBy { get; set; }
    }

    private class ReviewDbContext(DbContextOptions<ReviewDbContext> options) : DbContext(options)
    {
        private readonly int tenantId = 1;

        public DbSet<Document> Documents => Set<Document>();

        protected virtual bool HasTenantFilter => true;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (HasTenantFilter)
            {
                modelBuilder.Entity<Document>().HasQueryFilter(d => d.TenantId == tenantId);
            }

            modelBuilder.ApplySoftDeleteQueryFilter();
        }
    }

    private sealed class UnfilteredDbContext(DbContextOptions<ReviewDbContext> options) : ReviewDbContext(options)
    {
        protected override bool HasTenantFilter => false;
    }

    private sealed class TransientException : Exception;

    private sealed class RetryTransientStrategy(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, 2, TimeSpan.FromMilliseconds(1))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is TransientException;
    }

    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public List<int> ParameterCounts { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ParameterCounts.Add(command.Parameters.Count);

            return ValueTask.FromResult(result);
        }
    }
}
