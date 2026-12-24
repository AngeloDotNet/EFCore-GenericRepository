using ClassLibrary.EFCore.Interfaces;
using Bogus;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the repository behavior against a fresh, seeded in-memory database (10 people, ids 1-10) created for each test.
/// </summary>
public class RepositoryTests : InMemoryDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Person NewPerson(int id) => new Faker<Person>("it")
        .RuleFor(p => p.Id, _ => id)
        .RuleFor(p => p.Surname, f => f.Person.LastName)
        .RuleFor(p => p.Name, f => f.Person.FirstName)
        .RuleFor(p => p.AddressId, f => f.Random.Int(1, 10))
        .Generate();

    [Fact]
    public async Task GetAllAsync_ReturnsAllSeededEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entities = await repository.GetAllAsync(cancellationToken: Ct);

        Assert.Equal(10, entities.Count);
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetAllAsync_WithFilter_ReturnsOnlyMatchingEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entities = await repository.GetAllAsync(filter: x => x.Id >= 3 && x.Id <= 8, cancellationToken: Ct);

        Assert.Equal(6, entities.Count);
        Assert.All(entities, x => Assert.InRange(x.Id, 3, 8));
    }

    [Fact]
    public async Task GetAllAsync_Descending_ReturnsOrderedEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entities = await repository.GetAllAsync(orderBy: x => x.Id, ascending: false, cancellationToken: Ct);

        Assert.Equal(Enumerable.Range(1, 10).Reverse(), entities.Select(x => x.Id));
    }

    [Fact]
    public async Task GetByIdAsync_ExistingKey_ReturnsUntrackedEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entity = await repository.GetByIdAsync(2, Ct);

        Assert.NotNull(entity);
        Assert.Equal(2, entity.Id);
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByIdAsync_MissingKey_ReturnsNull()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        Assert.Null(await repository.GetByIdAsync(30, Ct));
    }

    [Fact]
    public async Task GetByIdAsync_SupportsNonIntKeys()
    {
        var options = new DbContextOptionsBuilder<GuidDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var dbContext = new GuidDbContext(options);
        var repository = new Repository<GuidEntity, Guid>(dbContext);
        var entity = new GuidEntity { Id = Guid.NewGuid(), Name = "guid" };

        await repository.CreateAsync(entity, Ct);

        var loaded = await repository.GetByIdAsync(entity.Id, Ct);

        Assert.Equal("guid", loaded?.Name);
    }

    [Fact]
    public async Task CreateAsync_PersistsEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var entity = NewPerson(11);

        await repository.CreateAsync(entity, Ct);

        var persisted = await dbContext.People.AsNoTracking().SingleOrDefaultAsync(p => p.Id == 11, Ct);

        Assert.NotNull(persisted);
        Assert.Equal(entity.Name, persisted.Name);
        Assert.Equal(entity.Surname, persisted.Surname);
    }

    [Fact]
    public async Task CreateAsync_NullEntity_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.CreateAsync(null!, Ct));
    }

    [Fact]
    public async Task UpdateAsync_PersistsChanges()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entity = await repository.GetByIdAsync(2, Ct);
        Assert.NotNull(entity);

        entity.Name = "Updated";
        entity.Surname = "Person";

        await repository.UpdateAsync(entity, Ct);

        var persisted = await dbContext.People.AsNoTracking().SingleAsync(p => p.Id == 2, Ct);

        Assert.Equal("Updated", persisted.Name);
        Assert.Equal("Person", persisted.Surname);
    }

    [Fact]
    public async Task DeleteAsync_RemovesEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entity = await repository.GetByIdAsync(4, Ct);
        await repository.DeleteAsync(entity!, Ct);

        Assert.Equal(9, await repository.CountAsync(cancellationToken: Ct));
        Assert.Null(await repository.GetByIdAsync(4, Ct));
    }

    [Fact]
    public async Task DeleteByIdAsync_RemovesEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await repository.DeleteByIdAsync(4, Ct);

        Assert.Equal(9, await repository.CountAsync(cancellationToken: Ct));
        Assert.False(await repository.AnyAsync(x => x.Id == 4, Ct));
    }

    [Fact]
    public async Task DeleteByIdAsync_AlreadyTrackedEntity_RemovesIt()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var tracked = await repository.FirstOrDefaultAsync(x => x.Id == 5, asTracking: true, cancellationToken: Ct);
        Assert.NotNull(tracked);

        await repository.DeleteByIdAsync(5, Ct);

        Assert.False(await repository.AnyAsync(x => x.Id == 5, Ct));
    }

    [Fact]
    public async Task FirstOrDefaultAsync_ReturnsMatchOrNull()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var found = await repository.FirstOrDefaultAsync(x => x.Id == 3, q => q.Include(p => p.Address), cancellationToken: Ct);

        Assert.NotNull(found);
        Assert.NotNull(found.Address);
        Assert.Empty(dbContext.ChangeTracker.Entries());
        Assert.Null(await repository.FirstOrDefaultAsync(x => x.Id == 99, cancellationToken: Ct));
    }

    [Fact]
    public async Task FirstOrDefaultAsync_AsTracking_TracksEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var found = await repository.FirstOrDefaultAsync(x => x.Id == 3, asTracking: true, cancellationToken: Ct);

        Assert.Equal(EntityState.Unchanged, dbContext.Entry(found!).State);
    }

    [Fact]
    public async Task AnyAndCountAsync_RespectFilter()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        Assert.True(await repository.AnyAsync(cancellationToken: Ct));
        Assert.True(await repository.AnyAsync(x => x.Id == 1, Ct));
        Assert.False(await repository.AnyAsync(x => x.Id > 10, Ct));
        Assert.Equal(10, await repository.CountAsync(cancellationToken: Ct));
        Assert.Equal(3, await repository.CountAsync(x => x.Id <= 3, Ct));
    }

    [Fact]
    public async Task RangeOperations_PersistAllEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await repository.CreateRangeAsync([NewPerson(11), NewPerson(12)], Ct);
        Assert.Equal(12, await repository.CountAsync(cancellationToken: Ct));

        var toUpdate = await repository.GetAllAsync(filter: x => x.Id > 10, cancellationToken: Ct);
        dbContext.ChangeTracker.Clear();
        foreach (var person in toUpdate)
        {
            person.Name = "Batch";
        }

        await repository.UpdateRangeAsync(toUpdate, Ct);
        Assert.Equal(2, await repository.CountAsync(x => x.Name == "Batch", Ct));

        await repository.DeleteRangeAsync(toUpdate, Ct);
        Assert.Equal(10, await repository.CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task AutoSaveDisabled_DefersPersistenceUntilUnitOfWorkSaves()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext, new RepositoryOptions { AutoSave = false });
        var unitOfWork = new UnitOfWork(dbContext);

        await repository.CreateAsync(NewPerson(11), Ct);
        Assert.Equal(10, await dbContext.People.AsNoTracking().CountAsync(Ct));

        await unitOfWork.SaveChangesAsync(Ct);
        Assert.Equal(11, await dbContext.People.AsNoTracking().CountAsync(Ct));
    }

    [Fact]
    public async Task GetAllPagingAsync_WithFilterAndIncludes_ReturnsExpectedPage()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var result = await repository.GetAllPagingAsync(2, 5, q => q.Include(p => p.Address), x => x.Id <= 10, x => x.Id, cancellationToken: Ct);

        Assert.Equal(10, result.TotalItems);
        Assert.Equal(2, result.TotalPages);
        Assert.Equal([6, 7, 8, 9, 10], result.Items.Select(x => x.Id));
        Assert.True(result.HasPreviousPage);
        Assert.False(result.HasNextPage);
    }

    [Fact]
    public async Task GetAllPagingAsync_WithoutOrderBy_OrdersByIdDeterministically()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var first = await repository.GetAllPagingAsync(1, 4, cancellationToken: Ct);
        var second = await repository.GetAllPagingAsync(2, 4, cancellationToken: Ct);
        var descending = await repository.GetAllPagingAsync(1, 4, ascending: false, cancellationToken: Ct);

        Assert.Equal([1, 2, 3, 4], first.Items.Select(x => x.Id));
        Assert.Equal([5, 6, 7, 8], second.Items.Select(x => x.Id));
        Assert.Equal([10, 9, 8, 7], descending.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task GetAllPagingAsync_Descending_HonorsOrderBy()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var result = await repository.GetAllPagingAsync(1, 5, orderBy: x => x.Id, ascending: false, cancellationToken: Ct);

        Assert.Equal([10, 9, 8, 7, 6], result.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task GetAllAsync_WithThenBy_AppliesSecondaryOrdering()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        // AddressId groups people; Id breaks the ties
        var ascending = await repository.GetAllAsync(orderBy: x => x.AddressId, thenBy: x => x.Id, cancellationToken: Ct);
        var descending = await repository.GetAllAsync(orderBy: x => x.AddressId, thenBy: x => x.Id, thenByAscending: false, cancellationToken: Ct);

        Assert.Equal(dbContext.People.AsNoTracking().AsEnumerable().OrderBy(x => x.AddressId).ThenBy(x => x.Id).Select(x => x.Id), ascending.Select(x => x.Id));
        Assert.Equal(dbContext.People.AsNoTracking().AsEnumerable().OrderBy(x => x.AddressId).ThenByDescending(x => x.Id).Select(x => x.Id), descending.Select(x => x.Id));
    }

    [Fact]
    public async Task GetAllAsync_ThenByWithoutOrderBy_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentException>(() => repository.GetAllAsync(thenBy: x => x.Id, cancellationToken: Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => repository.GetAllPagingAsync(1, 5, thenBy: x => x.Id, cancellationToken: Ct));
    }

    [Fact]
    public async Task GetAllPagingAsync_WithThenBy_AppliesSecondaryOrdering()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var page = await repository.GetAllPagingAsync(1, 10, orderBy: x => x.AddressId, thenBy: x => x.Id, thenByAscending: false, cancellationToken: Ct);

        Assert.Equal(dbContext.People.AsNoTracking().AsEnumerable().OrderBy(x => x.AddressId).ThenByDescending(x => x.Id).Select(x => x.Id), page.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task GetAllPagingAsync_PageBeyondLast_ReturnsEmptyItems()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var result = await repository.GetAllPagingAsync(5, 5, cancellationToken: Ct);

        Assert.Empty(result.Items);
        Assert.Equal(10, result.TotalItems);
        Assert.False(result.HasNextPage);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 0)]
    [InlineData(-1, 5)]
    public async Task GetAllPagingAsync_InvalidArguments_Throw(int pageNumber, int pageSize)
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetAllPagingAsync(pageNumber, pageSize, cancellationToken: Ct));
    }

    [Fact]
    public async Task GetAllPagingAsync_OffsetOverflow_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repository.GetAllPagingAsync(int.MaxValue, 10, cancellationToken: Ct));
    }

    [Fact]
    public async Task GetAllAsync_CancelledToken_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.GetAllAsync(cancellationToken: cts.Token));
    }

    [Theory]
    [InlineData(0, 10, 1, false, false)]
    [InlineData(10, 5, 1, false, true)]
    [InlineData(11, 5, 3, true, false)]
    [InlineData(10, 0, 1, false, false)]
    public void PaginatedResult_ComputesPageMetadata(int totalItems, int pageSize, int currentPage, bool hasPrevious, bool hasNext)
    {
        var result = new PaginatedResult<int> { TotalItems = totalItems, PageSize = pageSize, CurrentPage = currentPage };

        Assert.Equal(pageSize > 0 ? (int)Math.Ceiling(totalItems / (double)pageSize) : 0, result.TotalPages);
        Assert.Equal(hasPrevious, result.HasPreviousPage);

        Assert.Equal(hasNext, result.HasNextPage);
    }
}

public class GuidEntity : IEntity<Guid>
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
}

public class GuidDbContext(DbContextOptions<GuidDbContext> options) : DbContext(options)
{
    public DbSet<GuidEntity> Entities { get; set; }
}
