using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interfaces;
using ClassLibrary.EFCore.Specifications;
using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Verifies transactions, paging, includes, specifications and the query helpers on SQL Server.
/// </summary>
public class QueryAndTransactionIntegrationTests(SqlServerFixture fixture) : IntegrationTestBase(fixture), IClassFixture<SqlServerFixture>
{
    private sealed class EmployeesSpecification : Specification<Employee>
    {
        public EmployeesSpecification(bool split = false, int? page = null, int size = 3, int minSalary = 0)
        {
            Where(e => e.Salary >= minSalary);
            AddInclude(q => q.Include(e => e.Department));
            OrderByDescending(e => e.Salary);
            ThenBy(e => e.HiredOn);

            if (split)
            {
                EnableSplitQuery();
            }

            if (page is not null)
            {
                Paginate(page.Value, size);
            }
        }
    }

    private async Task SeedCompanyAsync()
    {
        await using var dbContext = Fixture.CreateContext();
        dbContext.Departments.AddRange(
            new Department { Id = 1, Name = "IT" },
            new Department { Id = 2, Name = "HR" });

        var hired = new DateTime(2024, 1, 1);
        var employees = new[]
        {
            (Id: 7, Dept: 1, Salary: 3000), (Id: 3, Dept: 1, Salary: 3000), (Id: 9, Dept: 2, Salary: 2000),
            (Id: 1, Dept: 2, Salary: 4000), (Id: 5, Dept: 1, Salary: 1000), (Id: 2, Dept: 1, Salary: 2000),
            (Id: 8, Dept: 2, Salary: 1500), (Id: 4, Dept: 2, Salary: 2500), (Id: 6, Dept: 1, Salary: 500)
        };

        dbContext.Employees.AddRange(employees.Select(e => new Employee
        {
            Id = e.Id,
            Name = $"emp{e.Id}",
            Salary = e.Salary,
            HiredOn = hired.AddDays(10 - e.Id),
            DepartmentId = e.Dept
        }));

        await dbContext.SaveChangesAsync(Ct);
    }

    [SqlServerFact]
    public async Task ExecuteInTransactionAsync_CommitsOnSuccess_AndRollsBackOnFailure()
    {
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Department>(dbContext);
        var unitOfWork = new UnitOfWork(dbContext);

        await unitOfWork.ExecuteInTransactionAsync(ct => repository.CreateAsync(new Department { Id = 1, Name = "committed" }, ct), Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await repository.CreateAsync(new Department { Id = 2, Name = "rolled back" }, ct);

            throw new InvalidOperationException("boom");
        }, Ct));

        await using var verify = Fixture.CreateContext();

        Assert.Equal(["committed"], await verify.Departments.AsNoTracking().Select(d => d.Name).ToListAsync(Ct));
    }

    [SqlServerFact]
    public async Task AutoSaveDisabled_PersistsEverythingInOneSaveChanges()
    {
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Department>(dbContext, new RepositoryOptions { AutoSave = false });
        var unitOfWork = new UnitOfWork(dbContext);

        await repository.CreateRangeAsync([new Department { Id = 1, Name = "a" }, new Department { Id = 2, Name = "b" }], Ct);

        await using (var before = Fixture.CreateContext())
        {
            Assert.Equal(0, await before.Departments.CountAsync(Ct));
        }

        Assert.Equal(2, await unitOfWork.SaveChangesAsync(Ct));

        await using var after = Fixture.CreateContext();
        Assert.Equal(2, await after.Departments.CountAsync(Ct));
    }

    [SqlServerFact]
    public async Task GetAllPagingAsync_WithoutOrderBy_IsDeterministicAndOrderedById()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Employee>(dbContext);

        var first = await repository.GetAllPagingAsync(1, 4, cancellationToken: Ct);
        var second = await repository.GetAllPagingAsync(2, 4, cancellationToken: Ct);
        var third = await repository.GetAllPagingAsync(3, 4, cancellationToken: Ct);

        Assert.Equal(9, first.TotalItems);
        Assert.Equal(3, first.TotalPages);
        Assert.Equal([1, 2, 3, 4], first.Items.Select(e => e.Id));
        Assert.Equal([5, 6, 7, 8], second.Items.Select(e => e.Id));
        Assert.Equal([9], third.Items.Select(e => e.Id));
        Assert.False(third.HasNextPage);
    }

    [SqlServerFact]
    public async Task GetAllPagingAsync_OrderByValueTypeWithThenBy_UsesBothKeys()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Employee>(dbContext);

        var page = await repository.GetAllPagingAsync(1, 9, orderBy: e => e.Salary, ascending: false, thenBy: e => e.HiredOn, thenByAscending: false, cancellationToken: Ct);

        // Salary descending; inside a tie (3000) the later HiredOn comes first, which here means the lower Id
        Assert.Equal([1, 3, 7, 4, 2, 9, 8, 5, 6], page.Items.Select(e => e.Id));
    }

    [SqlServerFact]
    public async Task GetAllAsync_WithIncludes_LoadsTheRelatedEntities()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Department>(dbContext);

        var departments = await repository.GetAllAsync(includes: q => q.Include(d => d.Employees), orderBy: d => d.Id, cancellationToken: Ct);

        Assert.Equal([5, 4], departments.Select(d => d.Employees.Count));
    }

    [SqlServerFact]
    public async Task GetByIdsAsync_ExistsAsync_AndProjection_TranslateToSql()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Employee>(dbContext);

        var some = await repository.GetByIdsAsync([1, 2, 99], cancellationToken: Ct);
        var projection = await repository.GetProjectedAsync(e => new { e.Id, Label = e.Name + "-" + e.Salary }, filter: e => e.Id <= 2, orderBy: e => e.Id, cancellationToken: Ct);

        Assert.Equal([1, 2], some.Select(e => e.Id).Order());
        Assert.True(await repository.ExistsAsync(9, Ct));
        Assert.False(await repository.ExistsAsync(99, Ct));
        Assert.Equal(["emp1-4000", "emp2-2000"], projection.Select(p => p.Label));
    }

    [SqlServerFact]
    public async Task AddOrUpdateAsync_CreatesThenUpdates()
    {
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Department>(dbContext);
        var department = new Department { Id = 1, Name = "first" };

        Assert.True(await repository.AddOrUpdateAsync(department, Ct));

        department.Name = "second";

        Assert.False(await repository.AddOrUpdateAsync(department, Ct));

        await using var verify = Fixture.CreateContext();
        Assert.Equal("second", (await verify.Departments.AsNoTracking().SingleAsync(Ct)).Name);
    }

    [SqlServerFact]
    public async Task Specification_FiltersIncludesAndOrdersOnSqlServer()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateSpecificationRepository<Employee>(dbContext);

        var result = await repository.GetAllAsync(new EmployeesSpecification(minSalary: 2000), Ct);

        Assert.All(result, e => Assert.NotNull(e.Department));
        Assert.Equal(
            result.OrderByDescending(e => e.Salary).ThenBy(e => e.HiredOn).Select(e => e.Id),
            result.Select(e => e.Id));
        Assert.Equal(6, result.Count);
    }

    [SqlServerFact]
    public async Task Specification_PagedWithSplitQuery_MatchesTheSingleQueryResult()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateSpecificationRepository<Employee>(dbContext);

        var single = await repository.GetPagedAsync(new EmployeesSpecification(page: 2, size: 3), Ct);
        var split = await repository.GetPagedAsync(new EmployeesSpecification(split: true, page: 2, size: 3), Ct);

        Assert.Equal(9, single.TotalItems);
        Assert.Equal(3, single.Items.Count);
        Assert.Equal(single.Items.Select(e => e.Id), split.Items.Select(e => e.Id));
        Assert.Equal(single.TotalItems, split.TotalItems);
    }

    [SqlServerFact]
    public async Task Specification_CountAndAny_UseTheFilters()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateSpecificationRepository<Employee>(dbContext);

        Assert.Equal(3, await repository.CountAsync(new EmployeesSpecification(minSalary: 3000), Ct));
        Assert.True(await repository.AnyAsync(new EmployeesSpecification(minSalary: 4000), Ct));
        Assert.False(await repository.AnyAsync(new EmployeesSpecification(minSalary: 99999), Ct));
        Assert.Equal(1, (await repository.FirstOrDefaultAsync(new EmployeesSpecification(), Ct))!.Id);
    }

    [SqlServerFact]
    public async Task QueryExtensions_WhereIfAndToPaginatedResult_Work()
    {
        await SeedCompanyAsync();
        await using var dbContext = Fixture.CreateContext();

        var page = await dbContext.Employees.AsNoTracking()
            .WhereIf(true, e => e.Salary >= 2000)
            .WhereIf(false, e => e.Salary > 100000)
            .OrderBy(e => e.Id)
            .ToPaginatedResultAsync(1, 4, Ct);

        Assert.Equal(6, page.TotalItems);
        Assert.Equal([1, 2, 3, 4], page.Items.Select(e => e.Id));
        Assert.Equal(["emp1", "emp2", "emp3", "emp4"], page.Map(e => e.Name).Items);
    }
}
