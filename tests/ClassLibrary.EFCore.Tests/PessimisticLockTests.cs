using ClassLibrary.EFCore.Locking;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the pessimistic lock guards and the generated SQL. Real row locks need SQL Server, PostgreSQL or MySQL,
/// so the locking itself is not exercised against a database here.
/// </summary>
public class PessimisticLockTests : SqliteDbContext
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore.SqlServer", "SELECT * FROM [t] WITH (UPDLOCK, ROWLOCK) WHERE [id] = {0}")]
    [InlineData("Npgsql.EntityFrameworkCore.PostgreSQL", "SELECT * FROM [t] WHERE [id] = {0} FOR UPDATE")]
    [InlineData("Pomelo.EntityFrameworkCore.MySql", "SELECT * FROM [t] WHERE [id] = {0} FOR UPDATE")]
    [InlineData("MySql.EntityFrameworkCore", "SELECT * FROM [t] WHERE [id] = {0} FOR UPDATE")]
    public void Build_UsesTheSyntaxOfTheProvider(string provider, string expected)
        => Assert.Equal(expected, PessimisticLockSql.Build(provider, "[t]", "[id]", "{0}"));

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore.Sqlite")]
    [InlineData("Microsoft.EntityFrameworkCore.InMemory")]
    [InlineData(null)]
    public void Build_UnsupportedProvider_Throws(string? provider)
        => Assert.Throws<NotSupportedException>(() => PessimisticLockSql.Build(provider, "[t]", "[id]", "{0}"));

    [Fact]
    public async Task GetByIdForUpdateAsync_WithoutTransaction_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.GetByIdForUpdateAsync(1, Ct));
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_UnsupportedProviderInsideTransaction_ThrowsNotSupported()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<Person, int>(dbContext);
        var unitOfWork = new UnitOfWork(dbContext);

        await using var transaction = await unitOfWork.BeginTransactionAsync(Ct);

        await Assert.ThrowsAsync<NotSupportedException>(() => repository.GetByIdForUpdateAsync(1, Ct));
    }

    [Fact]
    public async Task GetByIdForUpdateAsync_NullId_Throws()
    {
        using var dbContext = GetDbContext();
        var repository = new Repository<NullableKeyEntity, string>(dbContext);

        await Assert.ThrowsAsync<ArgumentNullException>(() => repository.GetByIdForUpdateAsync(null!, Ct));
    }

    private sealed class NullableKeyEntity : Interfaces.IEntity<string>
    {
        public string Id { get; set; } = null!;
    }
}
