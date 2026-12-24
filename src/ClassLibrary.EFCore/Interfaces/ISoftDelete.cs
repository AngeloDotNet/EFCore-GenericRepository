namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Marks an entity that is logically deleted instead of being removed from the database.
/// Combine it with <see cref="Extensions.ModelBuilderExtensions.ApplySoftDeleteQueryFilter(ModelBuilder)"/> to hide deleted rows from queries.
/// </summary>
public interface ISoftDelete
{
    /// <summary>
    /// Gets or sets a value indicating whether the entity has been logically deleted.
    /// </summary>
    bool IsDeleted { get; set; }

    /// <summary>
    /// Gets or sets the UTC date and time of the logical deletion, or <see langword="null"/> if the entity is not deleted.
    /// </summary>
    DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets or sets the user that deleted the entity, or <see langword="null"/> when not deleted or no user was available.
    /// </summary>
    string? DeletedBy { get; set; }
}
