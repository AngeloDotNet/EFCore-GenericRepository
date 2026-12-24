using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.Tests.DatabaseContext;

/// <summary>
/// Base class providing a fresh, seeded SQLite in-memory database for tests that need relational behavior
/// (bulk operations, transactions, constraints).
/// </summary>
public abstract class SqliteDbContext : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    protected SqliteDbContext() => connection.Open();

    protected UnitTestDbContext GetDbContext()
    {
        var options = new DbContextOptionsBuilder<UnitTestDbContext>()
            .UseSqlite(connection)
            .Options;

        var dbContext = new UnitTestDbContext(options);
        dbContext.Database.EnsureCreated();

        return dbContext;
    }

    public void Dispose()
    {
        connection.Dispose();
        GC.SuppressFinalize(this);
    }
}
