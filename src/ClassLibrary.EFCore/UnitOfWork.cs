using Microsoft.EntityFrameworkCore.Storage;

namespace ClassLibrary.EFCore;

/// <summary>
/// Default <see cref="IUnitOfWork"/> implementation backed by a <see cref="DbContext"/>.
/// </summary>
/// <param name="dbContext">The context shared with the repositories.</param>
public class UnitOfWork(DbContext dbContext) : IUnitOfWork
{
    private readonly DbContext dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));

    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => dbContext.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
        => dbContext.Database.BeginTransactionAsync(cancellationToken);

    /// <inheritdoc />
    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        await ExecuteInTransactionAsync<object?>(async ct =>
        {
            await action(ct).ConfigureAwait(false);

            return null;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var strategy = dbContext.Database.CreateExecutionStrategy();

        // A retry clears the change tracker, which would silently discard changes staged before this call
        if (strategy.RetriesOnFailure && dbContext.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Save or discard the pending changes first: with retries enabled, "
                + "all the changes of the transaction must be made inside the action.");
        }

        var isRetry = false;

        return await strategy.ExecuteAsync(async ct =>
        {
            // Entities of the failed attempt hold values and states that were rolled back
            if (isRetry)
            {
                dbContext.ChangeTracker.Clear();
            }

            isRetry = true;

            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            var result = await action(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);

            return result;
        }, cancellationToken).ConfigureAwait(false);
    }
}
