namespace ClassLibrary.EFCore;

/// <summary>
/// Configures the behavior of <see cref="Repository{TEntity, TKey}"/>.
/// </summary>
public class RepositoryOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether write operations (create, update, delete and their range variants)
    /// call <c>SaveChangesAsync</c> immediately. When <see langword="false"/>, changes are only tracked and must be
    /// persisted through <see cref="IUnitOfWork.SaveChangesAsync(CancellationToken)"/>. The default is <see langword="true"/>.
    /// </summary>
    public bool AutoSave { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether deleting an entity that implements <see cref="ISoftDelete"/> marks it as deleted
    /// instead of removing the row. When <see langword="false"/> every deletion is physical. The default is <see langword="true"/>.
    /// </summary>
    public bool SoftDeleteEnabled { get; set; } = true;
}
