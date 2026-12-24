using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Verifies <c>GetByIdForUpdateAsync</c> with real row locks (<c>UPDLOCK, ROWLOCK</c>) using two concurrent transactions.
/// A short <c>LOCK_TIMEOUT</c> turns "blocked" into a <see cref="SqlException"/> with number 1222, so the tests never hang.
/// </summary>
public class PessimisticLockIntegrationTests(SqlServerFixture fixture) : IntegrationTestBase(fixture), IClassFixture<SqlServerFixture>
{
    private const int LockTimeoutError = 1222;

    private static async Task SetLockTimeoutAsync(IntegrationDbContext dbContext)
        => await dbContext.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 500", Ct);

    /// <summary>
    /// Asserts that the operation fails because of a lock timeout. EF Core wraps the error in an <see cref="InvalidOperationException"/>
    /// for some operations (it treats 1222 as transient), so the <see cref="SqlException"/> is searched in the exception chain.
    /// </summary>
    private static async Task AssertLockTimeoutAsync(Func<Task> operation)
    {
        var exception = await Assert.ThrowsAnyAsync<Exception>(operation);

        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException { Number: LockTimeoutError })
            {
                return;
            }
        }

        Assert.Fail($"Expected a SQL Server lock timeout (error {LockTimeoutError}) but got: {exception}");
    }

    [SqlServerFact]
    public async Task GetByIdForUpdateAsync_ReturnsTrackedEntity_AndNullWhenMissing()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(Ct);

        var locked = await repository.GetByIdForUpdateAsync(1, Ct);
        var missing = await repository.GetByIdForUpdateAsync(99, Ct);

        Assert.NotNull(locked);
        Assert.Equal("owner1", locked.Owner);
        Assert.Equal(EntityState.Unchanged, dbContext.Entry(locked).State);
        Assert.Null(missing);
    }

    [SqlServerFact]
    public async Task GetByIdForUpdateAsync_WithoutTransaction_Throws()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.GetByIdForUpdateAsync(1, Ct));
    }

    [SqlServerFact]
    public async Task GetByIdForUpdateAsync_SecondTransactionWaitsForTheFirstToEnd()
    {
        await SeedAccountsAsync(1);
        await using var firstContext = Fixture.CreateContext();
        await using var secondContext = Fixture.CreateContext();
        var first = Fixture.CreateRepository<Account>(firstContext);
        var second = Fixture.CreateRepository<Account>(secondContext);

        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        await first.GetByIdForUpdateAsync(1, Ct);

        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(Ct);
        await SetLockTimeoutAsync(secondContext);

        await AssertLockTimeoutAsync(() => second.GetByIdForUpdateAsync(1, Ct));

        await firstTransaction.CommitAsync(Ct);

        var afterRelease = await second.GetByIdForUpdateAsync(1, Ct);
        Assert.NotNull(afterRelease);
    }

    [SqlServerFact]
    public async Task GetByIdForUpdateAsync_BlocksConcurrentUpdatesOfTheSameRowOnly()
    {
        await SeedAccountsAsync(2);
        await using var firstContext = Fixture.CreateContext();
        await using var secondContext = Fixture.CreateContext();
        var first = Fixture.CreateRepository<Account>(firstContext);
        var second = Fixture.CreateRepository<Account>(secondContext);

        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(Ct);
        await first.GetByIdForUpdateAsync(1, Ct);

        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(Ct);
        await SetLockTimeoutAsync(secondContext);

        // The locked row cannot be changed by another transaction...
        await AssertLockTimeoutAsync(() => second.ExecuteUpdateAsync(a => a.Id == 1, s => s.SetProperty(a => a.Balance, 1m), Ct));

        // ...while a different row is not affected
        Assert.Equal(1, await second.ExecuteUpdateAsync(a => a.Id == 2, s => s.SetProperty(a => a.Balance, 1m), Ct));
    }

    [SqlServerFact]
    public async Task LockedRowCanBeModifiedAndSavedInTheSameTransaction()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        var unitOfWork = new UnitOfWork(dbContext);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var account = await repository.GetByIdForUpdateAsync(1, ct);
            account!.Balance -= 5;
            await unitOfWork.SaveChangesAsync(ct);
        }, Ct);

        await using var verify = Fixture.CreateContext();
        Assert.Equal(5, (await verify.Accounts.AsNoTracking().SingleAsync(Ct)).Balance);
    }

    [SqlServerFact]
    public async Task GetByIdForUpdateAsync_HidesSoftDeletedRows_UnlessIncludingDeleted()
    {
        await SeedAccountsAsync(1);
        await using var dbContext = Fixture.CreateContext();
        var repository = Fixture.CreateRepository<Account>(dbContext);
        await repository.ExecuteDeleteAsync(a => a.Id == 1, Ct);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(Ct);

        Assert.Null(await repository.GetByIdForUpdateAsync(1, Ct));
        Assert.NotNull(await repository.IncludingDeleted().GetByIdForUpdateAsync(1, Ct));
    }
}
