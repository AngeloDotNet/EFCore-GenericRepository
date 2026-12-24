namespace ClassLibrary.EFCore.Locking;

/// <summary>
/// Builds the provider-specific SQL used to lock a single row for update.
/// </summary>
internal static class PessimisticLockSql
{
    /// <summary>
    /// Builds a <c>SELECT</c> that reads one row by key and locks it until the current transaction ends.
    /// </summary>
    /// <param name="providerName">The EF Core provider name (<c>Database.ProviderName</c>).</param>
    /// <param name="table">The already delimited table name, schema included.</param>
    /// <param name="keyColumn">The already delimited key column name.</param>
    /// <param name="parameterPlaceholder">The placeholder of the key parameter, for example <c>{0}</c>.</param>
    /// <returns>The SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no supported row lock syntax.</exception>
    public static string Build(string? providerName, string table, string keyColumn, string parameterPlaceholder)
    {
        if (providerName is not null)
        {
            if (providerName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                return $"SELECT * FROM {table} WITH (UPDLOCK, ROWLOCK) WHERE {keyColumn} = {parameterPlaceholder}";
            }

            if (providerName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) || providerName.Contains("MySql", StringComparison.OrdinalIgnoreCase))
            {
                return $"SELECT * FROM {table} WHERE {keyColumn} = {parameterPlaceholder} FOR UPDATE";
            }
        }

        throw new NotSupportedException($"Pessimistic row locking is not supported by the provider '{providerName}'. Supported providers: SQL Server, PostgreSQL, MySQL.");
    }
}
