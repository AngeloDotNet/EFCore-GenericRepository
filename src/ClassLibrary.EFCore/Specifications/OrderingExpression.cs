namespace ClassLibrary.EFCore.Specifications;

/// <summary>
/// Describes one ordering criterion of a specification.
/// </summary>
/// <typeparam name="T">The entity type.</typeparam>
/// <param name="KeySelector">The expression selecting the sort key.</param>
/// <param name="Descending"><see langword="true"/> to sort in descending order.</param>
public sealed record OrderingExpression<T>(Expression<Func<T, object>> KeySelector, bool Descending);
