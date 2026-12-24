using System.Text.Json;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Reads the SQL Server connection string used by the integration tests. It is looked up, in order, in the
/// <c>EFCORE_TESTS_SQLSERVER</c> environment variable (a CI secret) and in the git-ignored
/// <c>appsettings.IntegrationTests.json</c> file (<c>ConnectionStrings:SqlServer</c>). When neither is present the tests are skipped.
/// </summary>
public static class IntegrationSettings
{
    public const string EnvironmentVariable = "EFCORE_TESTS_SQLSERVER";

    public const string SkipReason = $"No SQL Server connection string: set the {EnvironmentVariable} environment variable or create appsettings.IntegrationTests.json (see the .example file).";

    public static string? ConnectionString { get; } = Read();

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(ConnectionString);

    private static string? Read()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);

        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment;
        }

        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.IntegrationTests.json");

        if (!File.Exists(path))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));

        return document.RootElement.TryGetProperty("ConnectionStrings", out var connectionStrings)
            && connectionStrings.TryGetProperty("SqlServer", out var value)
            ? value.GetString()
            : null;
    }
}

/// <summary>
/// A fact that is skipped when no SQL Server connection string is configured.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute([System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1) : base(sourceFilePath, sourceLineNumber)
    {
        if (!IntegrationSettings.IsConfigured)
        {
            Skip = IntegrationSettings.SkipReason;
        }
    }
}
