using ClassLibrary.EFCore.Interfaces;
using ClassLibrary.EFCore.Specifications;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the usability additions: nullable navigations in includes (no CS8619, the build treats warnings as errors),
/// the <c>GetPagedAsync</c> alias and optional tracking on list queries.
/// </summary>
public class ApiCompatibilityTests : InMemoryDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class WithChildSpecification : Specification<Parent>
    {
        public WithChildSpecification() => AddInclude(q => q.Include(p => p.Child));
    }

    private static NullableNavigationDbContext CreateNullableContext()
    {
        var options = new DbContextOptionsBuilder<NullableNavigationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var dbContext = new NullableNavigationDbContext(options);
        dbContext.Parents.Add(new Parent { Id = 1, Child = new Child { Id = 1 } });
        dbContext.Parents.Add(new Parent { Id = 2 });
        dbContext.SaveChanges();
        dbContext.ChangeTracker.Clear();

        return dbContext;
    }

    [Fact]
    public async Task Includes_AcceptNullableNavigationProperties()
    {
        using var dbContext = CreateNullableContext();
        var repository = new SpecificationRepository<Parent, int>(dbContext);

        var all = await repository.GetAllAsync(includes: q => q.Include(p => p.Child), orderBy: p => p.Id, cancellationToken: Ct);
        var byId = await repository.GetByIdAsync(1, q => q.Include(p => p.Child), cancellationToken: Ct);
        var first = await repository.FirstOrDefaultAsync(p => p.Id == 1, q => q.Include(p => p.Child), cancellationToken: Ct);
        var paged = await repository.GetAllPagingAsync(1, 10, includes: q => q.Include(p => p.Child), cancellationToken: Ct);
        var bySpecification = await repository.GetAllAsync(new WithChildSpecification(), Ct);

        Assert.NotNull(all[0].Child);
        Assert.Null(all[1].Child);
        Assert.NotNull(byId?.Child);
        Assert.NotNull(first?.Child);
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal(2, bySpecification.Count);
    }

    [Fact]
    public async Task GetPagedAsync_IsAnAliasOfGetAllPagingAsync()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var legacy = await repository.GetAllPagingAsync(2, 4, orderBy: p => p.Id, ascending: false, thenBy: p => p.Name, cancellationToken: Ct);
        var alias = await repository.GetPagedAsync(2, 4, orderBy: p => p.Id, ascending: false, thenBy: p => p.Name, cancellationToken: Ct);

        Assert.Equal(legacy.Items.Select(p => p.Id), alias.Items.Select(p => p.Id));
        Assert.Equal(legacy.TotalItems, alias.TotalItems);
        Assert.Equal(legacy.CurrentPage, alias.CurrentPage);
        Assert.Equal([6, 5, 4, 3], alias.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task GetPagedAsync_Alias_ValidatesArgumentsLikeTheOriginal()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetPagedAsync(0, 5, cancellationToken: Ct));
    }

    [Fact]
    public async Task GetAllAsync_AsTracking_TracksTheEntities_OtherwiseNot()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await repository.GetAllAsync(filter: p => p.Id <= 3, cancellationToken: Ct);
        Assert.Empty(dbContext.ChangeTracker.Entries());

        var tracked = await repository.GetAllAsync(filter: p => p.Id <= 3, asTracking: true, cancellationToken: Ct);

        Assert.Equal(3, dbContext.ChangeTracker.Entries<Person>().Count());
        Assert.All(tracked, p => Assert.Equal(EntityState.Unchanged, dbContext.Entry(p).State));
    }

    [Fact]
    public async Task GetAllAsync_Tracked_ChangesCanBeSavedThroughTheUnitOfWork()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var unitOfWork = new UnitOfWork(dbContext);

        var people = await repository.GetAllAsync(filter: p => p.Id <= 2, asTracking: true, cancellationToken: Ct);
        foreach (var person in people)
        {
            person.Name = "Edited";
        }

        await unitOfWork.SaveChangesAsync(Ct);

        Assert.Equal(2, await repository.CountAsync(p => p.Name == "Edited", Ct));
    }

    [Fact]
    public async Task Query_ReturnsAComposableNoTrackingQuery_AndTracksOnRequest()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var names = await repository.Query().Where(p => p.Id <= 3).OrderBy(p => p.Id).Select(p => p.Name).ToListAsync(Ct);
        Assert.Equal(3, names.Count);
        Assert.Empty(dbContext.ChangeTracker.Entries());

        var tracked = await repository.Query(asTracking: true).Where(p => p.Id <= 2).ToListAsync(Ct);
        Assert.Equal(2, dbContext.ChangeTracker.Entries<Person>().Count());
        Assert.Equal(2, tracked.Count);
    }

    [Fact]
    public async Task StreamAllAsync_YieldsTheSameEntitiesAsGetAllAsync()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var streamed = new List<Person>();
        await foreach (var person in repository.StreamAllAsync(filter: p => p.Id > 2, orderBy: p => p.Id, ascending: false, cancellationToken: Ct))
        {
            streamed.Add(person);
        }

        var listed = await repository.GetAllAsync(filter: p => p.Id > 2, orderBy: p => p.Id, ascending: false, cancellationToken: Ct);

        Assert.Equal(listed.Select(p => p.Id), streamed.Select(p => p.Id));
        Assert.NotEmpty(streamed);
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task StreamAllAsync_HonorsCancellation()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in repository.StreamAllAsync(cancellationToken: cts.Token))
            {
            }
        });
    }

    [Fact]
    public async Task GetAllPagingAsync_AsTracking_TracksTheEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await repository.GetPagedAsync(1, 3, asTracking: true, cancellationToken: Ct);

        Assert.Equal(3, dbContext.ChangeTracker.Entries<Person>().Count());
    }
}

public class Parent : IEntity<int>
{
    public int Id { get; set; }
    public Child? Child { get; set; }
}

public class Child : IEntity<int>
{
    public int Id { get; set; }
    public int ParentId { get; set; }
}

public class NullableNavigationDbContext(DbContextOptions<NullableNavigationDbContext> options) : DbContext(options)
{
    public DbSet<Parent> Parents { get; set; }
    public DbSet<Child> Children { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Parent>().HasOne(p => p.Child).WithOne().HasForeignKey<Child>(c => c.ParentId);
}
