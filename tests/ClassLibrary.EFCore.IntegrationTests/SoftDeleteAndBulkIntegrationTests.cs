using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Verifies soft delete, bulk operations and audit on SQL Server.
/// </summary>
public class SoftDeleteAndBulkIntegrationTests(SqlServerFixture fixture) : IntegrationTestBase(fixture), IClassFixture<SqlServerFixture>
{
    [SqlServerFact]
    public async Task ExecuteDeleteAsync_BecomesAnUpdate_AndTheFilterHidesTheRows()
    {
        await SeedAccountsAsync(5);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        var affected = await repository.ExecuteDeleteAsync(a => a.Id > 3, Ct);

        Assert.Equal(2, affected);
        Assert.Equal(3, await repository.CountAsync(cancellationToken: Ct));
        Assert.Equal(5, await repository.IncludingDeleted().CountAsync(cancellationToken: Ct));

        await using var verify = Fixture.CreateContext();
        var rows = await verify.Accounts.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id > 3).ToListAsync(Ct);

        Assert.All(rows, row =>
        {
            Assert.True(row.IsDeleted);
            Assert.Equal(SqlServerFixture.Now, row.DeletedAt);
            Assert.Equal("tester", row.DeletedBy);
        });
    }

    [SqlServerFact]
    public async Task ExecuteUpdateAsync_UpdatesOnlyTheMatchingRows()
    {
        await SeedAccountsAsync(5);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        var affected = await repository.ExecuteUpdateAsync(a => a.Id <= 2, s => s.SetProperty(a => a.Balance, 500m), Ct);

        Assert.Equal(2, affected);
        Assert.Equal(2, await repository.CountAsync(a => a.Balance == 500m, Ct));
    }

    [SqlServerFact]
    public async Task DeleteAsync_SoftDeletesOnlyTheSoftDeleteColumns()
    {
        await SeedAccountsAsync(2);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var account = (await repository.GetByIdAsync(1, Ct))!;

        await repository.DeleteAsync(account, Ct);

        Assert.Null(await repository.GetByIdAsync(1, Ct));

        await using var verify = Fixture.CreateContext();
        var row = await verify.Accounts.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == 1, Ct);

        Assert.True(row.IsDeleted);
        Assert.Equal("owner1", row.Owner);
        Assert.Equal(10m, row.Balance);
    }

    [SqlServerFact]
    public async Task DeleteRangeAsync_AndRestoreAsync_RoundTrip()
    {
        await SeedAccountsAsync(3);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var accounts = await repository.GetAllAsync(filter: a => a.Id <= 2, cancellationToken: Ct);

        await repository.DeleteRangeAsync(accounts, Ct);
        Assert.Equal(1, await repository.CountAsync(cancellationToken: Ct));

        dbContext.ChangeTracker.Clear();
        await repository.RestoreAsync(1, Ct);

        Assert.Equal(2, await repository.CountAsync(cancellationToken: Ct));
        var restored = (await repository.GetByIdAsync(1, Ct))!;
        Assert.False(restored.IsDeleted);
        Assert.Null(restored.DeletedAt);
        Assert.Null(restored.DeletedBy);
    }

    [SqlServerFact]
    public async Task SoftDeleteDisabled_DeletesPhysically()
    {
        await SeedAccountsAsync(2);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext, new RepositoryOptions { SoftDeleteEnabled = false });
        var account = (await repository.GetByIdAsync(1, Ct))!;

        await repository.DeleteAsync(account, Ct);
        await repository.ExecuteDeleteAsync(a => a.Id == 2, Ct);

        await using var verify = Fixture.CreateContext();
        Assert.Equal(0, await verify.Accounts.IgnoreQueryFilters().CountAsync(Ct));
    }

    [SqlServerFact]
    public async Task Audit_RoundTripsDateTimeOffsetAndKeepsCreationFieldsOnUpdate()
    {
        await using var dbContext = Fixture.CreateContext(user: "creator");
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var account = new Account { Id = 1, Owner = "a", Balance = 1 };

        await repository.CreateAsync(account, Ct);

        dbContext.ChangeTracker.Clear();
        var detached = (await repository.GetByIdAsync(1, Ct))!;
        detached.Balance = 2;
        detached.CreatedAt = default;
        detached.CreatedBy = null;
        await repository.UpdateAsync(detached, Ct);

        await using var verify = Fixture.CreateContext();
        var row = await verify.Accounts.AsNoTracking().SingleAsync(Ct);

        Assert.Equal(SqlServerFixture.Now, row.CreatedAt);
        Assert.Equal("creator", row.CreatedBy);
        Assert.Equal(SqlServerFixture.Now, row.UpdatedAt);
        Assert.Equal(2m, row.Balance);
    }

    [SqlServerFact]
    public async Task Paging_ExcludesSoftDeletedRows_AndOrdersByDecimalValue()
    {
        await SeedAccountsAsync(6);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        await repository.ExecuteDeleteAsync(a => a.Id == 6, Ct);

        var page = await repository.GetAllPagingAsync(1, 3, orderBy: a => a.Balance, ascending: false, cancellationToken: Ct);

        Assert.Equal(5, page.TotalItems);
        Assert.Equal([5, 4, 3], page.Items.Select(a => a.Id));
    }

    [SqlServerFact]
    public async Task AddOrUpdateAsync_UpdatesALogicallyDeletedRow_InsteadOfInsertingADuplicate()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        await repository.ExecuteDeleteAsync(a => a.Id == 1, Ct);

        var current = (await repository.IncludingDeleted().GetByIdAsync(1, Ct))!;
        current.IsDeleted = false;
        current.DeletedAt = null;
        current.Owner = "revived";

        var created = await repository.AddOrUpdateAsync(current, Ct);

        Assert.False(created);
        Assert.Equal("revived", (await repository.GetByIdAsync(1, Ct))!.Owner);
    }
}
