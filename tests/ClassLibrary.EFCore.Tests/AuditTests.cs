using ClassLibrary.EFCore.DependencyInjection;
using ClassLibrary.EFCore.Interceptors;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClassLibrary.EFCore.Tests;

/// <summary>
/// Verifies the automatic audit fields filled by <see cref="AuditSaveChangesInterceptor"/>.
/// </summary>
public class AuditTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestUserProvider(string? user) : ICurrentUserProvider
    {
        public string? GetCurrentUser() => user;
    }

    private static AuditDbContext CreateContext(TimeProvider time, ICurrentUserProvider? user)
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(time, user))
            .Options;

        return new AuditDbContext(options);
    }

    [Fact]
    public async Task Create_SetsCreationFieldsAndLeavesUpdateFieldsNull()
    {
        var time = new TestTimeProvider(Start);
        using var dbContext = CreateContext(time, new TestUserProvider("alice"));
        var repository = new Repository<AuditedEntity, int>(dbContext);

        var entity = new AuditedEntity { Id = 1, Name = "n" };
        await repository.CreateAsync(entity, Ct);

        Assert.Equal(Start, entity.CreatedAt);
        Assert.Equal("alice", entity.CreatedBy);
        Assert.Null(entity.UpdatedAt);
        Assert.Null(entity.UpdatedBy);
    }

    [Fact]
    public async Task Update_SetsUpdateFieldsAndKeepsCreationFields_EvenForDetachedEntities()
    {
        var time = new TestTimeProvider(Start);
        var user = new TestUserProvider("alice");
        using var dbContext = CreateContext(time, user);
        var repository = new Repository<AuditedEntity, int>(dbContext);
        await repository.CreateAsync(new AuditedEntity { Id = 1, Name = "n" }, Ct);

        time.Now = Start.AddHours(2);
        dbContext.ChangeTracker.Clear(); // a new request/scope would not track the created instance
        var detached = (await repository.GetByIdAsync(1, Ct))!;
        detached.Name = "changed";
        // Simulates a client sending back the entity without the creation data
        detached.CreatedAt = default;
        detached.CreatedBy = null;

        await repository.UpdateAsync(detached, Ct);

        var persisted = await dbContext.Entities.AsNoTracking().SingleAsync(Ct);

        Assert.Equal("changed", persisted.Name);
        Assert.Equal(Start, persisted.CreatedAt);
        Assert.Equal("alice", persisted.CreatedBy);
        Assert.Equal(Start.AddHours(2), persisted.UpdatedAt);
        Assert.Equal("alice", persisted.UpdatedBy);
    }

    [Fact]
    public async Task UserIsOptional_NoProviderOrNullUser_LeavesUserFieldsNull()
    {
        foreach (ICurrentUserProvider? provider in new ICurrentUserProvider?[] { null, new TestUserProvider(null) })
        {
            using var dbContext = CreateContext(new TestTimeProvider(Start), provider);
            var repository = new Repository<AuditedEntity, int>(dbContext);

            var entity = new AuditedEntity { Id = 1, Name = "n" };
            await repository.CreateAsync(entity, Ct);
            entity.Name = "x";
            await repository.UpdateAsync(entity, Ct);

            Assert.Equal(Start, entity.CreatedAt);
            Assert.Null(entity.CreatedBy);
            Assert.NotNull(entity.UpdatedAt);
            Assert.Null(entity.UpdatedBy);
        }
    }

    [Fact]
    public async Task EntitiesWithoutIAuditable_AreIgnored()
    {
        using var dbContext = CreateContext(new TestTimeProvider(Start), new TestUserProvider("alice"));
        var repository = new Repository<PlainEntity, int>(dbContext);

        await repository.CreateAsync(new PlainEntity { Id = 1 }, Ct);

        Assert.Equal(1, await repository.CountAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task AddAuditingAndUseAuditing_WireTheInterceptorThroughDependencyInjection()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new TestTimeProvider(Start));
        services.AddScoped<ICurrentUserProvider>(_ => new TestUserProvider("bob"));
        services.AddAuditing();
        services.AddDbContext<AuditDbContext>((sp, o) => o.UseInMemoryDatabase(dbName).UseAuditing(sp));
        services.AddGenericRepository<AuditDbContext>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<AuditedEntity, int>>();

        var entity = new AuditedEntity { Id = 1, Name = "n" };
        await repository.CreateAsync(entity, Ct);

        Assert.Equal(Start, entity.CreatedAt);
        Assert.Equal("bob", entity.CreatedBy);
    }

    [Fact]
    public async Task AddAuditing_WithoutCustomTimeProvider_UsesSystemClockAndWorksWithoutUserProvider()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddAuditing();
        services.AddDbContext<AuditDbContext>((sp, o) => o.UseInMemoryDatabase(dbName).UseAuditing(sp));
        services.AddGenericRepository<AuditDbContext>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<AuditedEntity, int>>();

        var before = DateTimeOffset.UtcNow;
        var entity = new AuditedEntity { Id = 1, Name = "n" };
        await repository.CreateAsync(entity, Ct);

        Assert.True(entity.CreatedAt >= before);
        Assert.Null(entity.CreatedBy);
    }
}

public class AuditedEntity : IEntity<int>, IAuditable
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public class PlainEntity : IEntity<int>
{
    public int Id { get; set; }
}

public class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public DbSet<AuditedEntity> Entities { get; set; }
    public DbSet<PlainEntity> Plain { get; set; }
}
