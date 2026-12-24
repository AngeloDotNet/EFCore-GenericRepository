using System.Linq.Expressions;
using ClassLibrary.EFCore.Specifications;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the specification pattern against the seeded in-memory database (10 people, ids 1-10).
/// </summary>
public class SpecificationTests : InMemoryDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class PeopleSpecification : Specification<Person>
    {
        public PeopleSpecification(Action<PeopleSpecification> configure) => configure(this);

        public PeopleSpecification Filter(Expression<Func<Person, bool>> predicate) { Where(predicate); return this; }
        public PeopleSpecification Include() { AddInclude(q => q.Include(p => p.Address)); return this; }
        public PeopleSpecification Ascending(Expression<Func<Person, object>> key) { OrderBy(key); return this; }
        public PeopleSpecification Descending(Expression<Func<Person, object>> key) { OrderByDescending(key); return this; }
        public PeopleSpecification Then(Expression<Func<Person, object>> key, bool descending = false)
        {
            if (descending) { ThenByDescending(key); } else { ThenBy(key); }
            return this;
        }
        public PeopleSpecification Page(int number, int size) { Paginate(number, size); return this; }
        public PeopleSpecification Tracked() { EnableTracking(); return this; }
        public PeopleSpecification Split() { EnableSplitQuery(); return this; }
    }

    private static PeopleSpecification Spec() => new(_ => { });

    [Fact]
    public async Task GetAllAsync_CombinesCriteriaWithAnd()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);
        var spec = Spec().Filter(p => p.Id >= 3).Filter(p => p.Id <= 6).Ascending(p => p.Id);

        var result = await repository.GetAllAsync(spec, Ct);

        Assert.Equal([3, 4, 5, 6], result.Select(p => p.Id));
        Assert.Empty(dbContext.ChangeTracker.Entries());
    }

    [Fact]
    public async Task GetAllAsync_AppliesIncludesAndOrderings()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);
        var spec = Spec().Include().Ascending(p => p.AddressId).Then(p => p.Id, descending: true);

        var result = await repository.GetAllAsync(spec, Ct);

        Assert.All(result, p => Assert.NotNull(p.Address));
        Assert.Equal(dbContext.People.AsNoTracking().AsEnumerable().OrderBy(p => p.AddressId).ThenByDescending(p => p.Id).Select(p => p.Id),
            result.Select(p => p.Id));
    }

    [Fact]
    public async Task GetAllAsync_Paged_ReturnsOnlyThePage_OrderedByIdWhenNoOrdering()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        var result = await repository.GetAllAsync(Spec().Page(2, 4), Ct);

        Assert.Equal([5, 6, 7, 8], result.Select(p => p.Id));
    }

    [Fact]
    public async Task GetAllAsync_AsTracking_TracksEntities()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        var result = await repository.GetAllAsync(Spec().Filter(p => p.Id <= 2).Tracked(), Ct);

        Assert.Equal(2, dbContext.ChangeTracker.Entries<Person>().Count());
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task FirstOrDefaultAsync_ReturnsFirstByOrderingOrNull()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        var last = await repository.FirstOrDefaultAsync(Spec().Descending(p => p.Id).Page(3, 1), Ct);
        var none = await repository.FirstOrDefaultAsync(Spec().Filter(p => p.Id > 99), Ct);

        Assert.Equal(10, last?.Id); // paging is ignored by FirstOrDefaultAsync
        Assert.Null(none);
    }

    [Fact]
    public async Task CountAndAnyAsync_UseOnlyTheCriteria()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);
        var spec = Spec().Filter(p => p.Id <= 4).Include().Descending(p => p.Id).Page(2, 1);

        Assert.Equal(4, await repository.CountAsync(spec, Ct));
        Assert.True(await repository.AnyAsync(spec, Ct));
        Assert.False(await repository.AnyAsync(Spec().Filter(p => p.Id > 99), Ct));
    }

    [Fact]
    public async Task GetPagedAsync_ReturnsPageWithTotals()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);
        var spec = Spec().Filter(p => p.Id <= 9).Include().Descending(p => p.Id).Page(2, 4);

        var page = await repository.GetPagedAsync(spec, Ct);

        Assert.Equal(9, page.TotalItems);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(2, page.CurrentPage);
        Assert.Equal([5, 4, 3, 2], page.Items.Select(p => p.Id));
        Assert.All(page.Items, p => Assert.NotNull(p.Address));
    }

    [Fact]
    public async Task GetPagedAsync_WithoutOrdering_OrdersById()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        var page = await repository.GetPagedAsync(Spec().Page(1, 3), Ct);

        Assert.Equal([1, 2, 3], page.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task GetPagedAsync_WithoutPaging_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.GetPagedAsync(Spec(), Ct));
    }

    [Fact]
    public async Task NullSpecification_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetAllAsync((ISpecification<Person>)null!, Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.FirstOrDefaultAsync((ISpecification<Person>)null!, Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.CountAsync((ISpecification<Person>)null!, Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.AnyAsync((ISpecification<Person>)null!, Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetPagedAsync(null!, Ct));
    }

    [Fact]
    public void Specification_Configuration_IsValidated()
    {
        Assert.Throws<InvalidOperationException>(() => Spec().Then(p => p.Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => Spec().Page(0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Spec().Page(1, 0));
        Assert.Throws<ArgumentNullException>(() => Spec().Filter(null!));
    }

    [Fact]
    public void Specification_PrimaryOrdering_ReplacesPreviousOrderings()
    {
        var spec = Spec().Ascending(p => p.Id).Then(p => p.Name).Descending(p => p.Surname);

        Assert.Single(spec.Orderings);
        Assert.True(spec.Orderings[0].Descending);
    }
}

/// <summary>
/// Verifies the specification options that need a relational provider (split query, query filters).
/// </summary>
public class RelationalSpecificationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public RelationalSpecificationTests() => connection.Open();

    public void Dispose()
    {
        connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class ItemsSpecification : Specification<SoftItem>
    {
        public ItemsSpecification(bool ignoreFilters = false, bool split = false)
        {
            if (ignoreFilters)
            {
                DisableQueryFilters();
            }

            if (split)
            {
                EnableSplitQuery();
            }

            OrderBy(i => i.Id);
        }
    }

    private SoftDbContext CreateContext()
    {
        var dbContext = new SoftDbContext(new DbContextOptionsBuilder<SoftDbContext>().UseSqlite(connection).Options);
        dbContext.Database.EnsureCreated();
        dbContext.Items.AddRange(Enumerable.Range(1, 4).Select(i => new SoftItem { Id = i, Name = $"item{i}", IsDeleted = i == 4 }));
        dbContext.SaveChanges();
        dbContext.ChangeTracker.Clear();

        return dbContext;
    }

    [Fact]
    public async Task DisableQueryFilters_ReturnsLogicallyDeletedEntities()
    {
        using var dbContext = CreateContext();
        var repository = new SpecificationRepository<SoftItem, int>(dbContext);

        Assert.Equal(3, (await repository.GetAllAsync(new ItemsSpecification(), Ct)).Count);
        Assert.Equal(4, (await repository.GetAllAsync(new ItemsSpecification(ignoreFilters: true), Ct)).Count);
        Assert.Equal(4, await repository.CountAsync(new ItemsSpecification(ignoreFilters: true), Ct));
    }

    [Fact]
    public async Task EnableSplitQuery_ExecutesOnARelationalProvider()
    {
        using var dbContext = CreateContext();
        var repository = new SpecificationRepository<SoftItem, int>(dbContext);

        var result = await repository.GetAllAsync(new ItemsSpecification(split: true), Ct);

        Assert.Equal([1, 2, 3], result.Select(i => i.Id));
    }
}
