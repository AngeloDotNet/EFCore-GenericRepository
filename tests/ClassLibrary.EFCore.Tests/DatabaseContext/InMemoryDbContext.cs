using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.Tests.DatabaseContext;

/// <summary>
/// Base class providing a fresh, seeded in-memory database for every test.
/// </summary>
public abstract class InMemoryDbContext
{
    protected UnitTestDbContext GetDbContext()
    {
        var options = new DbContextOptionsBuilder<UnitTestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var dbContext = new UnitTestDbContext(options);
        dbContext.Database.EnsureCreated();

        return dbContext;
    }
}
