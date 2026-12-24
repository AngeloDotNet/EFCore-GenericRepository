using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Verifies optimistic concurrency with the native SQL Server <c>rowversion</c>.
/// </summary>
public class RowVersionIntegrationTests(SqlServerFixture fixture) : IntegrationTestBase(fixture), IClassFixture<SqlServerFixture>
{
    [SqlServerFact]
    public async Task CreateAsync_SqlServerGeneratesTheRowVersion()
    {
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var account = new Account { Id = 1, Owner = "a", Balance = 10 };

        await repository.CreateAsync(account, Ct);

        Assert.Equal(8, account.RowVersion.Length);
        Assert.Contains(account.RowVersion, b => b != 0);
    }

    [SqlServerFact]
    public async Task UpdateAsync_ChangesTheRowVersion()
    {
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var account = new Account { Id = 1, Owner = "a", Balance = 10 };
        await repository.CreateAsync(account, Ct);
        var before = account.RowVersion.ToArray();

        account.Balance = 20;
        await repository.UpdateAsync(account, Ct);

        Assert.NotEqual(before, account.RowVersion);
    }

    [SqlServerFact]
    public async Task UpdateAsync_StaleRowVersion_ThrowsDbUpdateConcurrencyException()
    {
        await SeedAccountsAsync(1);
        await using var firstContext = Fixture.CreateContext();
        await using var secondContext = Fixture.CreateContext();
        var first = Fixture.CreateRepository<Account>(firstContext);
        var second = Fixture.CreateRepository<Account>(secondContext);

        var stale = (await first.GetByIdAsync(1, Ct))!;
        var current = (await second.GetByIdAsync(1, Ct))!;
        current.Balance = 999;
        await second.UpdateAsync(current, Ct);

        stale.Balance = 1;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.UpdateAsync(stale, Ct));
    }

    [SqlServerFact]
    public async Task DeleteAndHardDelete_StaleRowVersion_ThrowDbUpdateConcurrencyException()
    {
        await SeedAccountsAsync(2);
        await using var firstContext = Fixture.CreateContext();
        await using var secondContext = Fixture.CreateContext();
        var first = Fixture.CreateRepository<Account>(firstContext);
        var second = Fixture.CreateRepository<Account>(secondContext);

        var staleOne = (await first.GetByIdAsync(1, Ct))!;
        var staleTwo = (await first.GetByIdAsync(2, Ct))!;

        foreach (var id in new[] { 1, 2 })
        {
            var current = (await second.GetByIdAsync(id, Ct))!;
            current.Owner = "changed";
            await second.UpdateAsync(current, Ct);
        }

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.DeleteAsync(staleOne, Ct));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => first.HardDeleteAsync(staleTwo, Ct));
    }

    [SqlServerFact]
    public async Task UpdateAsync_WithCurrentRowVersion_Succeeds()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        var account = (await repository.GetByIdAsync(1, Ct))!;
        account.Balance = 77;
        await repository.UpdateAsync(account, Ct);

        await using var verify = Fixture.CreateContext();
        Assert.Equal(77, (await verify.Accounts.AsNoTracking().SingleAsync(Ct)).Balance);
    }

    [SqlServerFact]
    public async Task DeleteByIdAsync_ExistingRowWithRowVersion_SoftDeletesIt()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        await repository.DeleteByIdAsync(1, Ct);

        await using var verify = Fixture.CreateContext();
        var row = await verify.Accounts.IgnoreQueryFilters().AsNoTracking().SingleAsync(Ct);

        Assert.True(row.IsDeleted);
    }

    [SqlServerFact]
    public async Task HardDeleteByIdAndRestoreAsync_ExistingRowWithRowVersion_Work()
    {
        await SeedAccountsAsync(2);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        await repository.DeleteByIdAsync(1, Ct);
        dbContext.ChangeTracker.Clear();
        await repository.RestoreAsync(1, Ct);
        dbContext.ChangeTracker.Clear();
        await repository.HardDeleteByIdAsync(2, Ct);

        await using var verify = Fixture.CreateContext();
        var rows = await verify.Accounts.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);

        Assert.Single(rows);
        Assert.False(rows[0].IsDeleted);
    }
}
