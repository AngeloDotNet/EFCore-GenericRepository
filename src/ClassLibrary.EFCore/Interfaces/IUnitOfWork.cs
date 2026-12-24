using Microsoft.EntityFrameworkCore.Storage;

namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Coordinates persistence and transactions across all repositories that share the same <see cref="DbContext"/>.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Persists all pending changes to the database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the number of state entries written to the database.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a new database transaction. The caller is responsible for committing and disposing it.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the started transaction.</returns>
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="action"/> inside a transaction, honoring the provider's execution strategy. The transaction is
    /// committed when the action completes and rolled back if it throws.
    /// </summary>
    /// <param name="action">The work to execute. It may be retried by the execution strategy, so it must be idempotent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="action"/> inside a transaction and returns its result. See
    /// <see cref="ExecuteInTransactionAsync(Func{CancellationToken, Task}, CancellationToken)"/> for details.
    /// </summary>
    /// <typeparam name="TResult">The type of the value returned by the action.</typeparam>
    /// <param name="action">The work to execute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task whose result is the value returned by <paramref name="action"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="action"/> is <see langword="null"/>.</exception>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> action, CancellationToken cancellationToken = default);
}
