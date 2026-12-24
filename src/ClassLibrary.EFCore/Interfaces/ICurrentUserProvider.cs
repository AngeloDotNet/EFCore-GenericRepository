namespace ClassLibrary.EFCore.Interfaces;

/// <summary>
/// Supplies the identity recorded in the audit fields. Implementing it is optional: without a registered
/// provider, or when it returns <see langword="null"/>, the user fields are left <see langword="null"/>.
/// </summary>
public interface ICurrentUserProvider
{
    /// <summary>
    /// Gets the identifier of the current user (user name, e-mail, id...), or <see langword="null"/> when there is none.
    /// </summary>
    /// <returns>The current user identifier, or <see langword="null"/>.</returns>
    string? GetCurrentUser();
}
