using ClassLibrary.EFCore.Interfaces;
using ClassLibrary.EFCore.DependencyInjection;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the service registration extensions.
/// </summary>
public class DependencyInjectionTests
{
    private static ServiceProvider BuildProvider(Action<RepositoryOptions>? configure = null)
    {
        var dbName = Guid.NewGuid().ToString();

        return new ServiceCollection()
            .AddGenericRepository<UnitTestDbContext>(o => o.UseInMemoryDatabase(dbName), configure)
            .BuildServiceProvider();
    }

    [Fact]
    public void AddGenericRepository_ResolvesRepositoryAndUnitOfWork()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<Repository<Person, int>>(scope.ServiceProvider.GetRequiredService<IRepository<Person, int>>());
        Assert.IsType<UnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
    }

    [Fact]
    public void AddGenericRepository_SharesTheSameDbContextInstanceWithinAScope()
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        var concrete = scope.ServiceProvider.GetRequiredService<UnitTestDbContext>();
        var abstraction = scope.ServiceProvider.GetRequiredService<DbContext>();
        var repository = (Repository<Person, int>)scope.ServiceProvider.GetRequiredService<IRepository<Person, int>>();

        Assert.Same(concrete, abstraction);
        Assert.Same(concrete, repository.DbContext);
    }

    [Fact]
    public async Task AddGenericRepository_AppliesRepositoryOptions()
    {
        using var provider = BuildProvider(o => o.AutoSave = false);
        using var scope = provider.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<UnitTestDbContext>();
        await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        var repository = scope.ServiceProvider.GetRequiredService<IRepository<Person, int>>();
        await repository.DeleteByIdAsync(1, TestContext.Current.CancellationToken);

        Assert.Equal(10, await dbContext.People.AsNoTracking().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AddGenericRepository_NullServices_Throws()
        => Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddGenericRepository<UnitTestDbContext>());

#pragma warning disable CS0618 // Obsolete member kept for backward compatibility
    [Fact]
    public void AddRepositoryRegistration_StillRegistersRepository()
    {
        var services = new ServiceCollection();
        services.AddDbContext<UnitTestDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddRepositoryRegistration<UnitTestDbContext>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IRepository<Person, int>>());
    }
#pragma warning restore CS0618
}
