namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Base class of the integration tests: every test starts from empty tables.
/// </summary>
public abstract class IntegrationTestBase(SqlServerFixture fixture) : IAsyncLifetime
{
    protected SqlServerFixture Fixture { get; } = fixture;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (IntegrationSettings.IsConfigured)
        {
            await Fixture.ResetAsync();
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected async Task SeedAccountsAsync(int count)
    {
        await using var dbContext = Fixture.CreateContext();
        dbContext.Accounts.AddRange(Enumerable.Range(1, count).Select(i => new Account { Id = i, Owner = $"owner{i}", Balance = i * 10m }));
        await dbContext.SaveChangesAsync(Ct);
    }
}
