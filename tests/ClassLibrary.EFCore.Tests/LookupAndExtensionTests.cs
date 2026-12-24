using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interfaces;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the lookup, projection and upsert methods of the repository and the query extensions.
/// </summary>
public class LookupAndExtensionTests : InMemoryDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetByIdAsync_WithIncludes_LoadsRelatedEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entity = await repository.GetByIdAsync(2, q => q.Include(p => p.Address), cancellationToken: Ct);

        Assert.NotNull(entity?.Address);
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetByIdAsync_AsTracking_TracksEntity()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entity = await repository.GetByIdAsync(2, null, asTracking: true, cancellationToken: Ct);

        Assert.Equal(EntityState.Unchanged, dbContext.Entry(entity!).State);
    }

    [Fact]
    public async Task GetByIdsAsync_ReturnsExistingEntitiesOnly()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var entities = await repository.GetByIdsAsync([1, 3, 99], cancellationToken: Ct);

        Assert.Equal([1, 3], entities.Select(x => x.Id).Order());
    }

    [Fact]
    public async Task GetByIdsAsync_EmptyOrNull()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        Assert.Empty(await repository.GetByIdsAsync([], cancellationToken: Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetByIdsAsync(null!, cancellationToken: Ct));
    }

    [Fact]
    public async Task ExistsAsync_ReflectsPresence()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        Assert.True(await repository.ExistsAsync(1, Ct));
        Assert.False(await repository.ExistsAsync(99, Ct));
    }

    [Fact]
    public async Task GetProjectedAsync_ReturnsProjectionWithFilterAndOrder()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var result = await repository.GetProjectedAsync(p => new { p.Id, FullName = p.Name + " " + p.Surname },
            filter: p => p.Id <= 3, orderBy: p => p.Id, ascending: false, cancellationToken: Ct);

        Assert.Equal([3, 2, 1], result.Select(x => x.Id));
        Assert.All(result, x => Assert.False(string.IsNullOrWhiteSpace(x.FullName)));
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task AddOrUpdateAsync_CreatesWhenMissingAndUpdatesWhenPresent()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var person = new Person { Id = 20, Name = "New", Surname = "Person", AddressId = 1 };

        Assert.True(await repository.AddOrUpdateAsync(person, Ct));
        Assert.Equal("New", (await repository.GetByIdAsync(20, Ct))!.Name);

        person.Name = "Changed";

        Assert.False(await repository.AddOrUpdateAsync(person, Ct));
        Assert.Equal("Changed", (await repository.GetByIdAsync(20, Ct))!.Name);
        Assert.Equal(11, await repository.CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task AddOrUpdateAsync_DetachedExistingEntity_Updates()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var detached = (await repository.GetByIdAsync(2, Ct))!;
        detached.Name = "Upserted";

        Assert.False(await repository.AddOrUpdateAsync(detached, Ct));
        Assert.Equal("Upserted", (await repository.GetByIdAsync(2, Ct))!.Name);
    }

    [Fact]
    public async Task AddOrUpdateAsync_NullEntity_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AddOrUpdateAsync(null!, Ct));
    }

    [Fact]
    public async Task WhereIf_AppliesPredicateOnlyWhenConditionIsTrue()
    {
        using var dbContext = GetDbContext();

        Assert.Equal(3, await dbContext.People.WhereIf(true, p => p.Id <= 3).CountAsync(Ct));
        Assert.Equal(10, await dbContext.People.WhereIf(false, p => p.Id <= 3).CountAsync(Ct));
    }

    [Fact]
    public async Task ToPaginatedResultAsync_ReturnsPageAndMetadata()
    {
        using var dbContext = GetDbContext();

        var page = await dbContext.People.OrderBy(p => p.Id).ToPaginatedResultAsync(2, 4, Ct);

        Assert.Equal(10, page.TotalItems);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal([5, 6, 7, 8], page.Items.Select(x => x.Id));
        Assert.True(page.HasPreviousPage);
        Assert.True(page.HasNextPage);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 0)]
    public async Task ToPaginatedResultAsync_InvalidArguments_Throw(int pageNumber, int pageSize)
    {
        using var dbContext = GetDbContext();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => dbContext.People.ToPaginatedResultAsync(pageNumber, pageSize, Ct));
    }

    [Fact]
    public void PaginatedResult_Map_ConvertsItemsAndKeepsMetadata()
    {
        var source = new PaginatedResult<int> { TotalItems = 20, PageSize = 5, CurrentPage = 2, Items = [1, 2, 3] };

        var mapped = source.Map(i => $"#{i}");

        Assert.Equal(["#1", "#2", "#3"], mapped.Items);
        Assert.Equal(20, mapped.TotalItems);
        Assert.Equal(5, mapped.PageSize);
        Assert.Equal(2, mapped.CurrentPage);
    }
}
