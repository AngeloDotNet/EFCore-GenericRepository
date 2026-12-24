using ClassLibrary.EFCore.Interfaces;
using ClassLibrary.EFCore.DependencyInjection;
using ClassLibrary.EFCore.Tests.DatabaseContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies that specification support is opt-in.
/// </summary>
public class SpecificationRegistrationTests : InMemoryDbContext
{
    private static ServiceCollection BaseServices()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddGenericRepository<UnitTestDbContext>(o => o.UseInMemoryDatabase(dbName));

        return services;
    }

    [Fact]
    public void AddGenericRepository_DoesNotRegisterSpecificationSupport()
    {
        using var provider = BaseServices().BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IRepository<Person, int>>());
        Assert.Null(scope.ServiceProvider.GetService<ISpecificationRepository<Person, int>>());
    }

    [Fact]
    public void AddSpecificationSupport_RegistersTheSpecificationRepository_OnTopOfTheSameContext()
    {
        var services = BaseServices();
        services.AddSpecificationSupport();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var repository = scope.ServiceProvider.GetRequiredService<ISpecificationRepository<Person, int>>();

        Assert.IsType<SpecificationRepository<Person, int>>(repository);
        Assert.Same(scope.ServiceProvider.GetRequiredService<UnitTestDbContext>(), ((Repository<Person, int>)repository).DbContext);
    }

    [Fact]
    public void AddSpecificationSupport_NullServices_Throws()
        => Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddSpecificationSupport());

    [Fact]
    public async Task IncludingDeleted_KeepsSpecificationSupport()
    {
        using var dbContext = GetDbContext();
        var repository = new SpecificationRepository<Person, int>(dbContext);

        ISpecificationRepository<Person, int> view = repository.IncludingDeleted();
        IRepository<Person, int> asBase = ((IRepository<Person, int>)repository).IncludingDeleted();

        Assert.IsType<SpecificationRepository<Person, int>>(view);
        Assert.IsType<SpecificationRepository<Person, int>>(asBase);
        Assert.Equal(10, await view.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void PlainRepository_DoesNotExposeSpecificationMembers()
        => Assert.False(typeof(ISpecificationRepository<Person, int>).IsAssignableFrom(typeof(Repository<Person, int>)));
}
