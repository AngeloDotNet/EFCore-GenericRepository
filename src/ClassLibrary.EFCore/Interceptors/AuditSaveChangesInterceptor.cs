using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ClassLibrary.EFCore.Interceptors;

/// <summary>
/// Fills the <see cref="IAuditable"/> fields of added and modified entities whenever the context saves its changes.
/// </summary>
/// <remarks>Bulk operations such as <c>ExecuteUpdate</c> and <c>ExecuteDelete</c> bypass the change tracker and therefore the interceptor.</remarks>
/// <param name="timeProvider">The source of the current UTC time.</param>
/// <param name="currentUserProvider">The optional source of the current user.</param>
public class AuditSaveChangesInterceptor(TimeProvider timeProvider, ICurrentUserProvider? currentUserProvider = null) : SaveChangesInterceptor
{
    private readonly TimeProvider timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAudit(eventData.Context);

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyAudit(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAudit(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var user = currentUserProvider?.GetCurrentUser();

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedBy = user;
                    break;

                case EntityState.Modified:
                    // Update() marks every property as modified: the creation data must never be overwritten
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    entry.Property(e => e.CreatedBy).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = user;
                    break;
            }
        }
    }
}
