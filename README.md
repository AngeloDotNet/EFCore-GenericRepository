![EF Core Generic Repository](https://raw.githubusercontent.com/AngeloDotNet/EFCore-GenericRepository/main/banner.png)

# Entity Framework Core Generic Repository

🇮🇹 [Leggi in italiano](https://github.com/AngeloDotNet/EFCore-GenericRepository/blob/main/README.it.md)

![Build](https://img.shields.io/github/actions/workflow/status/angelodotnet/EFCore-GenericRepository/dotnet.yml?branch=main&style=for-the-badge)
![License](https://img.shields.io/github/license/angelodotnet/EFCore-GenericRepository?style=for-the-badge)

A lightweight generic repository and unit of work for Entity Framework Core, to avoid rewriting the same CRUD, query and paging code in every project.

[![Latest release](https://img.shields.io/github/v/release/AngeloDotNet/EFCore-GenericRepository?style=flat-square)](https://github.com/AngeloDotNet/EFCore-GenericRepository/releases/latest)

**Installation**

Starting with version 1.1, the package *NET10Library.EFCore* is published on the `nuget.aepserver.it` feed (requires the .NET 10 SDK). Add the feed once, then add the package:

```shell
dotnet nuget add source http://nuget.aepserver.it/v3/index.json --name aepserver --allow-insecure-connections
dotnet add package NET10Library.EFCore
```

The feed is served over plain HTTP, hence `--allow-insecure-connections`: the download is not encrypted. NuGet.org only has the earlier 1.0 versions.

**Entity requirements**

Entities must implement `IEntity<TKey>` and have a parameterless constructor:

```csharp
public class Person : IEntity<int>
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public Address? Address { get; set; }
}
```

**Configuration**

Register your `DbContext` and the repository services in one call:

```csharp
builder.Services.AddGenericRepository<MyDbContext>(options => options.UseSqlServer(connectionString));
```

If the `DbContext` is already registered with `AddDbContext`, use the overload without the options action. Repository behavior can be tuned with `RepositoryOptions`:

```csharp
builder.Services.AddGenericRepository<MyDbContext>(configure: options =>
{
    // Persist changes only when IUnitOfWork.SaveChangesAsync is called (default: true)
    options.AutoSave = false;
});
```

`IRepository<TEntity, TKey>` and `IUnitOfWork` share the same scoped `DbContext` instance.

**Usage**

Inject `IRepository<TEntity, TKey>` and use it:

```csharp
public class PeopleService(IRepository<Person, int> repository)
{
    public Task<IReadOnlyList<Person>> GetAdultsAsync(CancellationToken ct)
        => repository.GetAllAsync(
            includes: q => q.Include(p => p.Address),
            filter: p => p.Age >= 18,
            orderBy: p => p.Name,
            thenBy: p => p.Id,
            cancellationToken: ct);

    public Task<Person?> GetAsync(int id, CancellationToken ct) => repository.GetByIdAsync(id, ct);

    public Task CreateAsync(Person person, CancellationToken ct) => repository.CreateAsync(person, ct);
}
```

Single-entity queries and counts:

```csharp
var first = await repository.FirstOrDefaultAsync(p => p.Name == "Mario");
var exists = await repository.AnyAsync(p => p.Id == 1);
var total = await repository.CountAsync(p => p.Age >= 18);
```

A secondary ordering can be added with `thenBy` / `thenByAscending` (it requires `orderBy`).

More lookups, projections and upsert:

```csharp
var withAddress = await repository.GetByIdAsync(1, q => q.Include(p => p.Address));
var some = await repository.GetByIdsAsync([1, 2, 3]);
var exists = await repository.ExistsAsync(42);

// Loads only the selected columns
var names = await repository.GetProjectedAsync(p => new PersonDto(p.Id, p.Name), filter: p => p.Age >= 18);

// true when the entity was created, false when it was updated
var created = await repository.AddOrUpdateAsync(person);
```

Query extensions (`ClassLibrary.EFCore.Extensions`) work on any `IQueryable<T>`:

```csharp
var page = await dbContext.People
    .WhereIf(!string.IsNullOrEmpty(search), p => p.Name.Contains(search!))
    .OrderBy(p => p.Name)
    .ToPaginatedResultAsync(pageNumber: 1, pageSize: 20);

PaginatedResult<PersonDto> dtoPage = page.Map(p => new PersonDto(p.Id, p.Name));
```

Paging (results are ordered by `Id` when `orderBy` is not specified, so pages are deterministic):

```csharp
PaginatedResult<Person> page = await repository.GetPagedAsync(pageNumber: 2, pageSize: 20, orderBy: p => p.Name);

// page.Items, page.TotalItems, page.TotalPages, page.HasPreviousPage, page.HasNextPage
```

Custom queries and projections with `Query()` (query filters such as soft delete are applied; the result is a deferred `IQueryable<T>`):

```csharp
var names = await repository.Query().Where(p => p.Age >= 18).Select(p => p.Name).ToListAsync();
```

Streaming of large result sets, one entity at a time (the connection stays open until the enumeration ends):

```csharp
await foreach (var person in repository.StreamAllAsync(filter: p => p.Age >= 18, orderBy: p => p.Id))
{
    // process person
}
```

Batch operations save once for the whole set:

```csharp
await repository.CreateRangeAsync(newPeople);
await repository.UpdateRangeAsync(changedPeople);
await repository.DeleteRangeAsync(oldPeople);
```

Bulk operations run a single SQL statement and bypass change tracking:

```csharp
await repository.ExecuteUpdateAsync(p => p.Age < 18, s => s.SetProperty(p => p.IsMinor, true));
await repository.ExecuteDeleteAsync(p => p.IsDeleted);
```

**Auditing**

Implement `IAuditable` on the entities to get `CreatedAt`/`CreatedBy` and `UpdatedAt`/`UpdatedBy` filled automatically (UTC, via `TimeProvider`). `UpdatedAt` and `UpdatedBy` stay `null` until the first update, and the user fields are `null` whenever no user is available.

```csharp
public class Person : IEntity<int>, IAuditable
{
    public int Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

// Optional: tell the library who the current user is
public class HttpUserProvider(IHttpContextAccessor accessor) : ICurrentUserProvider
{
    public string? GetCurrentUser() => accessor.HttpContext?.User.Identity?.Name;
}

builder.Services.AddScoped<ICurrentUserProvider, HttpUserProvider>();
builder.Services.AddAuditing();
builder.Services.AddDbContext<MyDbContext>((sp, options) => options.UseSqlServer(connectionString).UseAuditing(sp));
builder.Services.AddGenericRepository<MyDbContext>();
```

The interceptor runs on every `SaveChanges`; bulk operations (`ExecuteUpdateAsync`, `ExecuteDeleteAsync`) bypass it.

**Soft delete**

Implement `ISoftDelete` (`IsDeleted`, `DeletedAt`, `DeletedBy`) and call `ApplySoftDeleteQueryFilter()` in `OnModelCreating` to hide the deleted rows from every query:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    // ... your configuration ...
    modelBuilder.ApplySoftDeleteQueryFilter();
}
```

`DeleteAsync`, `DeleteByIdAsync`, `DeleteRangeAsync` and `ExecuteDeleteAsync` then mark the rows as deleted (only the soft delete columns are written; `DeletedBy` is filled when an `ICurrentUserProvider` is registered). Entities that do not implement `ISoftDelete` are still deleted physically, and you can switch soft delete off globally with `options.SoftDeleteEnabled = false`.

```csharp
await repository.DeleteByIdAsync(id);              // logical deletion
await repository.RestoreAsync(id);                 // clears IsDeleted / DeletedAt / DeletedBy
await repository.HardDeleteByIdAsync(id);          // physical deletion, always

var everything = await repository.IncludingDeleted().GetAllAsync();   // deleted rows included
```

Deletions made directly on the `DbContext` (`Remove`) are not converted: only the repository applies the soft delete.

`ApplySoftDeleteQueryFilter()` registers a named filter, `SoftDelete`, and `IncludingDeleted()` ignores only that one: your other query filters, for example tenant isolation, stay in force. A filter already declared without a name on the same entity is kept (under the name `Entity`); filters you declare after the call must be named, because EF Core does not allow named and unnamed filters on the same entity. If you hide deleted rows with a filter of your own instead, `IncludingDeleted()` does not ignore it. `DisableQueryFilters()` in a specification, and `IgnoreQueryFilters()` without arguments, still ignore **every** filter.

**Optimistic concurrency**

Implement `IConcurrencyAware` (a `byte[] RowVersion`) and call `ApplyConcurrencyTokens()` in `OnModelCreating`. Every update and delete then checks the token, and a stale entity makes EF Core throw `DbUpdateConcurrencyException`, which the repository does not wrap:

```csharp
try
{
    await repository.UpdateAsync(person);
}
catch (DbUpdateConcurrencyException)
{
    // somebody else changed the row: reload it and decide how to merge
    var current = await repository.GetByIdAsync(person.Id);
}
```

SQL Server generates the `rowversion` value itself; with providers that have no native row version (SQLite, in-memory) the application, a trigger or an interceptor must change the token on every update.

**Specifications (optional)**

The specification pattern is an opt-in feature: nothing about it is registered or required by default, and `IRepository<TEntity, TKey>` has no specification members. If you prefer the `filter`/`includes`/`orderBy` parameters of the repository methods, just ignore this section.

To use it, enable it explicitly and inject `ISpecificationRepository<TEntity, TKey>` where you need it (it extends `IRepository<TEntity, TKey>`, so everything above still works on it):

```csharp
builder.Services.AddGenericRepository<MyDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddSpecificationSupport();   // opt in: registers ISpecificationRepository<,>
```

`AddSpecificationSupport()` needs `AddGenericRepository` (or your own `DbContext` registration). Without the call, `ISpecificationRepository<,>` cannot be resolved and the rest of the library is unaffected. Outside dependency injection, create `new SpecificationRepository<TEntity, TKey>(dbContext)` instead of `Repository<TEntity, TKey>`. Choose it per consumer: services that do not need specifications keep injecting `IRepository<TEntity, TKey>`.

A specification encapsulates a query in a reusable, testable class: filters (combined with AND), includes, multiple orderings, paging and query options.

```csharp
public class ActiveAdultsSpecification : Specification<Person>
{
    public ActiveAdultsSpecification(int page, int size)
    {
        Where(p => p.IsActive);
        Where(p => p.Age >= 18);
        AddInclude(q => q.Include(p => p.Address));
        OrderBy(p => p.Name);
        ThenByDescending(p => p.Id);
        Paginate(page, size);

        // Optional: EnableTracking(); EnableSplitQuery(); DisableQueryFilters();
    }
}

var spec = new ActiveAdultsSpecification(page: 1, size: 20);

// repository is an ISpecificationRepository<Person, int>
IReadOnlyList<Person> people = await repository.GetAllAsync(spec);
Person? first = await repository.FirstOrDefaultAsync(spec);     // paging is ignored
int count = await repository.CountAsync(spec);                   // only the filters are used
bool any = await repository.AnyAsync(spec);
PaginatedResult<Person> page = await repository.GetPagedAsync(spec);   // requires Paginate(...)
```

Without an explicit ordering, paged specifications are ordered by `Id`. `EnableSplitQuery` only has effect with relational providers.

**Pessimistic locking**

When an optimistic check is not enough, lock the row for the length of a transaction. `GetByIdForUpdateAsync` reads the entity and locks it (`UPDLOCK, ROWLOCK` on SQL Server, `FOR UPDATE` on PostgreSQL and MySQL; only SQL Server is covered by the integration tests, the PostgreSQL and MySQL syntax is untested); other transactions that try to update or lock it wait until yours ends. It requires an active transaction and returns a tracked entity:

```csharp
await unitOfWork.ExecuteInTransactionAsync(async ct =>
{
    var account = await accounts.GetByIdForUpdateAsync(id, ct);
    account!.Balance -= amount;

    await unitOfWork.SaveChangesAsync(ct);   // use AutoSave = false, or call repository.UpdateAsync
}, cancellationToken);
```

It throws `InvalidOperationException` outside a transaction and `NotSupportedException` with providers that have no row lock syntax (SQLite, in-memory); only single-column primary keys are supported. Keep these transactions short: long ones block other writers and can cause deadlocks. An entity already tracked by the context is reloaded with the locked values, unless it has pending changes, which are kept.

**Unit of work and transactions**

```csharp
public class TransferService(IRepository<Account, int> accounts, IUnitOfWork unitOfWork)
{
    public Task TransferAsync(Account from, Account to, CancellationToken ct)
        => unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await accounts.UpdateAsync(from, token);
            await accounts.UpdateAsync(to, token);
        }, ct);
}
```

With `AutoSave = false`, call `unitOfWork.SaveChangesAsync()` to persist the pending changes in one go.

When the provider retries on transient failures (`EnableRetryOnFailure`), the whole action runs again with an empty change tracker. Read the entities **inside** the action, and save or discard any pending changes before calling `ExecuteInTransactionAsync`: otherwise it throws `InvalidOperationException`.

**Behavior notes**

- Read methods use no-tracking queries. Pass `asTracking: true` to `GetAllAsync`, `GetPagedAsync`, `FirstOrDefaultAsync` or `GetByIdAsync` to get tracked entities that you can modify and save with `IUnitOfWork.SaveChangesAsync`.
- `GetPagedAsync` and `GetAllPagingAsync` are the same method under two names; both are supported.
- `IRepository<TEntity, TKey>` gained many members in version 1.1 (no default implementations): if you implement it yourself, for example in a hand-written fake, you must implement the new members too. Mocking libraries are not affected.
- Created and updated entities are no longer detached after saving, so database-generated values are available on the instance and the context keeps its normal change tracking.
- Because created entities stay tracked, updating a different instance with the same key in the same context throws; reuse the tracked instance or clear the change tracker (a new scope per request avoids the issue).
- EF Core exceptions (`DbUpdateException`, `DbUpdateConcurrencyException`) are propagated as they are, instead of being wrapped in `InvalidOperationException` as in earlier versions.
- `DeleteByIdAsync`, `HardDeleteByIdAsync` and `RestoreAsync` do not load the entity, unless auto save is off, the entity has a concurrency token or query filters besides soft delete, or the id is the default value. They throw `DbUpdateConcurrencyException` when no visible row has that id.

**Composite keys**

Composite primary keys are not supported: `IEntity<TKey>` exposes a single `Id`, and every method that works by key relies on it. These methods cannot be used with composite-key entities: `GetByIdAsync`, `GetByIdsAsync`, `ExistsAsync`, `DeleteByIdAsync`, `HardDeleteByIdAsync`, `RestoreAsync`, `AddOrUpdateAsync` and `GetByIdForUpdateAsync`. The default ordering by `Id` used by paging (`GetAllPagingAsync`, `GetPagedAsync`) is also not available: always pass an explicit `orderBy`, or order the specification yourself.

The methods that do not look entities up by key work as usual, for example `GetAllAsync` and `FirstOrDefaultAsync` with a filter, `CountAsync`, `AnyAsync`, `GetProjectedAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, the `*Range` methods, `ExecuteUpdateAsync`, `ExecuteDeleteAsync` and the specifications. Note that the entity still has to implement `IEntity<TKey>` to be used with the repository: for a composite-key entity the `Id` property would have to be a `[NotMapped]` placeholder, and it must never end up in a query (this is why the key-based methods and the default paging order fail). For tables with a composite key it is usually simpler to query and modify them directly through the `DbContext`. These limits are untested with a real composite-key model.

**Migration**

`AddRepositoryRegistration<TDbContext>()` is obsolete: replace it with `AddGenericRepository<TDbContext>()`. Unlike the old method, it registers `DbContext` as the same instance as `TDbContext`.

**Tests**

The tests use xUnit v3. Run them with:

```shell
dotnet run --project tests/ClassLibrary.EFCore.Tests
```

The integration tests (`tests/ClassLibrary.EFCore.IntegrationTests`) run against a real SQL Server: row version, row locks, bulk operations, soft delete, transactions and specifications. They create and drop a uniquely named database on the server you point them to, and are skipped when no connection string is configured. Provide it, in order of precedence, with:

- the `EFCORE_TESTS_SQLSERVER` environment variable (in CI, a repository secret with the same name);
- a git-ignored `appsettings.IntegrationTests.json` next to the project (copy `appsettings.IntegrationTests.json.example` and edit the `ConnectionStrings:SqlServer` value).

The login needs permission to create and drop databases.

```shell
dotnet run --project tests/ClassLibrary.EFCore.IntegrationTests
```

**Contribute**

The project is continuously evolving. Contributions are welcome: feel free to open an issue or submit a pull request on the `main` branch.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Give a Star

If you find this project helpful, please give it a ⭐ on GitHub to show your support.
