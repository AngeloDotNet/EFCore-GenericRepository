using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies behavior that needs a relational provider: bulk operations, transactions and exception propagation.
/// </summary>
public class SqliteRepositoryTests : SqliteDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecuteUpdateAsync_UpdatesMatchingRows()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var updated = await repository.ExecuteUpdateAsync(x => x.Id <= 3, s => s.SetProperty(p => p.Name, "Bulk"), Ct);

        Assert.Equal(3, updated);
        Assert.Equal(3, await repository.CountAsync(x => x.Name == "Bulk", Ct));
    }

    [Fact]
    public async Task ExecuteDeleteAsync_DeletesMatchingRows()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var deleted = await repository.ExecuteDeleteAsync(x => x.Id > 7, Ct);

        Assert.Equal(3, deleted);
        Assert.Equal(7, await repository.CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task ExecuteBulkOperations_NullArguments_Throw()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.ExecuteDeleteAsync(null!, Ct));
        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.ExecuteUpdateAsync(x => true, null!, Ct));
    }

    [Fact]
    public async Task CreateAsync_ForeignKeyViolation_PropagatesDbUpdateException()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        var person = new Person { Id = 50, Name = "A", Surname = "B", AddressId = 999 };

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.CreateAsync(person, Ct));
    }

    [Fact]
    public async Task CreateAsync_DuplicateKey_PropagatesDbUpdateException_AndKeepsTheExistingRow()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var existing = await repository.GetByIdAsync(1, Ct);

        // Same primary key as a row that already exists in the database but is not tracked
        var duplicate = new Person { Id = 1, Name = "Duplicate", Surname = "Key", AddressId = 1 };

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => repository.CreateAsync(duplicate, Ct));

        Assert.IsNotType<InvalidOperationException>(exception);
        Assert.NotNull(exception.InnerException); // the original provider error is preserved
        dbContext.ChangeTracker.Clear();
        Assert.Equal(existing!.Name, (await repository.GetByIdAsync(1, Ct))!.Name);
        Assert.Equal(10, await repository.CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task DeleteByIdAsync_MissingKey_PropagatesConcurrencyException()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repository.DeleteByIdAsync(999, Ct));
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_Commits_WhenActionSucceeds()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext, new RepositoryOptions { AutoSave = false });
        var unitOfWork = new UnitOfWork(dbContext);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await repository.DeleteByIdAsync(1, ct);
            await repository.DeleteByIdAsync(2, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }, Ct);

        Assert.Equal(8, await dbContext.People.AsNoTracking().CountAsync(Ct));
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_RollsBack_WhenActionThrows()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext, new RepositoryOptions { AutoSave = false });
        var unitOfWork = new UnitOfWork(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await repository.DeleteByIdAsync(1, ct);
            await unitOfWork.SaveChangesAsync(ct);

            throw new InvalidOperationException("boom");
        }, Ct));

        dbContext.ChangeTracker.Clear();

        Assert.Equal(10, await dbContext.People.AsNoTracking().CountAsync(Ct));
    }

    [Fact]
    public async Task ExecuteInTransactionAsync_ReturnsActionResult()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var unitOfWork = new UnitOfWork(dbContext);

        var count = await unitOfWork.ExecuteInTransactionAsync(ct => repository.CountAsync(cancellationToken: ct), Ct);

        Assert.Equal(10, count);
    }
}
