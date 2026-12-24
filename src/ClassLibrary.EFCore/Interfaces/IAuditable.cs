namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Marks an entity whose creation and modification metadata is filled automatically by
/// <see cref="Interceptors.AuditSaveChangesInterceptor"/> when changes are saved.
/// </summary>
public interface IAuditable
{
    /// <summary>
    /// Gets or sets the UTC date and time the entity was created.
    /// </summary>
    DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the user that created the entity, or <see langword="null"/> when no user is available.
    /// </summary>
    string? CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets the UTC date and time of the last modification, or <see langword="null"/> if the entity was never modified.
    /// </summary>
    DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the user that last modified the entity, or <see langword="null"/> when never modified or no user was available.
    /// </summary>
    string? UpdatedBy { get; set; }
}
