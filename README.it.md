![EF Core Generic Repository](https://raw.githubusercontent.com/AngeloDotNet/EFCore-GenericRepository/main/banner.png)

# Entity Framework Core Generic Repository

🇬🇧 [Read in English](https://github.com/AngeloDotNet/EFCore-GenericRepository/blob/main/README.md)

![Build](https://img.shields.io/github/actions/workflow/status/angelodotnet/EFCore-GenericRepository/dotnet.yml?branch=main&style=for-the-badge)
![License](https://img.shields.io/github/license/angelodotnet/EFCore-GenericRepository?style=for-the-badge)

Un repository generico e una unit of work leggeri per Entity Framework Core, per non riscrivere in ogni progetto lo stesso codice di CRUD, query e paginazione.

[![Latest release](https://img.shields.io/github/v/release/AngeloDotNet/EFCore-GenericRepository?style=flat-square)](https://github.com/AngeloDotNet/EFCore-GenericRepository/releases/latest)

**Installazione**

Dalla versione 1.1 il pacchetto *NET10Library.EFCore* è pubblicato sul feed `nuget.aepserver.it` (richiede l'SDK .NET 10). Aggiungi il feed una volta, poi il pacchetto:

```shell
dotnet nuget add source http://nuget.aepserver.it/v3/index.json --name aepserver --allow-insecure-connections
dotnet add package NET10Library.EFCore
```

Il feed è servito in HTTP semplice, da qui `--allow-insecure-connections`: il download non è cifrato. Su NuGet.org ci sono solo le versioni 1.0 precedenti.

**Requisiti delle entità**

Le entità devono implementare `IEntity<TKey>` e avere un costruttore senza parametri:

```csharp
public class Person : IEntity<int>
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public Address? Address { get; set; }
}
```

**Configurazione**

Registra il `DbContext` e i servizi del repository con una sola chiamata:

```csharp
builder.Services.AddGenericRepository<MyDbContext>(options => options.UseSqlServer(connectionString));
```

Se il `DbContext` è già registrato con `AddDbContext`, usa l'overload senza l'azione sulle opzioni. Il comportamento del repository si regola con `RepositoryOptions`:

```csharp
builder.Services.AddGenericRepository<MyDbContext>(configure: options =>
{
    // Salva le modifiche solo quando viene chiamato IUnitOfWork.SaveChangesAsync (default: true)
    options.AutoSave = false;
});
```

`IRepository<TEntity, TKey>` e `IUnitOfWork` condividono la stessa istanza scoped del `DbContext`.

**Utilizzo**

Inietta `IRepository<TEntity, TKey>` e usalo:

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

Query su una singola entità e conteggi:

```csharp
var first = await repository.FirstOrDefaultAsync(p => p.Name == "Mario");
var exists = await repository.AnyAsync(p => p.Id == 1);
var total = await repository.CountAsync(p => p.Age >= 18);
```

Un ordinamento secondario si aggiunge con `thenBy` / `thenByAscending` (richiede `orderBy`).

Altre ricerche, proiezioni e upsert:

```csharp
var withAddress = await repository.GetByIdAsync(1, q => q.Include(p => p.Address));
var some = await repository.GetByIdsAsync([1, 2, 3]);
var exists = await repository.ExistsAsync(42);

// Carica solo le colonne selezionate
var names = await repository.GetProjectedAsync(p => new PersonDto(p.Id, p.Name), filter: p => p.Age >= 18);

// true se l'entità è stata creata, false se è stata aggiornata
var created = await repository.AddOrUpdateAsync(person);
```

Le estensioni di query (`ClassLibrary.EFCore.Extensions`) funzionano su qualsiasi `IQueryable<T>`:

```csharp
var page = await dbContext.People
    .WhereIf(!string.IsNullOrEmpty(search), p => p.Name.Contains(search!))
    .OrderBy(p => p.Name)
    .ToPaginatedResultAsync(pageNumber: 1, pageSize: 20);

PaginatedResult<PersonDto> dtoPage = page.Map(p => new PersonDto(p.Id, p.Name));
```

Paginazione (se `orderBy` non è specificato i risultati sono ordinati per `Id`, così le pagine sono deterministiche):

```csharp
PaginatedResult<Person> page = await repository.GetPagedAsync(pageNumber: 2, pageSize: 20, orderBy: p => p.Name);

// page.Items, page.TotalItems, page.TotalPages, page.HasPreviousPage, page.HasNextPage
```

Query personalizzate e proiezioni con `Query()` (i query filter, come il soft delete, sono applicati; il risultato è un `IQueryable<T>` a esecuzione differita):

```csharp
var names = await repository.Query().Where(p => p.Age >= 18).Select(p => p.Name).ToListAsync();
```

Streaming di grandi volumi di dati, un'entità alla volta (la connessione resta aperta fino alla fine dell'enumerazione):

```csharp
await foreach (var person in repository.StreamAllAsync(filter: p => p.Age >= 18, orderBy: p => p.Id))
{
    // elabora person
}
```

Le operazioni batch salvano una sola volta per l'intero insieme:

```csharp
await repository.CreateRangeAsync(newPeople);
await repository.UpdateRangeAsync(changedPeople);
await repository.DeleteRangeAsync(oldPeople);
```

Le operazioni bulk eseguono una singola istruzione SQL e bypassano il change tracking:

```csharp
await repository.ExecuteUpdateAsync(p => p.Age < 18, s => s.SetProperty(p => p.IsMinor, true));
await repository.ExecuteDeleteAsync(p => p.IsDeleted);
```

**Audit**

Implementa `IAuditable` sulle entità per avere `CreatedAt`/`CreatedBy` e `UpdatedAt`/`UpdatedBy` valorizzati automaticamente (UTC, tramite `TimeProvider`). `UpdatedAt` e `UpdatedBy` restano `null` fino alla prima modifica, e i campi utente sono `null` ogni volta che non è disponibile un utente.

```csharp
public class Person : IEntity<int>, IAuditable
{
    public int Id { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

// Facoltativo: indica alla libreria chi è l'utente corrente
public class HttpUserProvider(IHttpContextAccessor accessor) : ICurrentUserProvider
{
    public string? GetCurrentUser() => accessor.HttpContext?.User.Identity?.Name;
}

builder.Services.AddScoped<ICurrentUserProvider, HttpUserProvider>();
builder.Services.AddAuditing();
builder.Services.AddDbContext<MyDbContext>((sp, options) => options.UseSqlServer(connectionString).UseAuditing(sp));
builder.Services.AddGenericRepository<MyDbContext>();
```

L'interceptor viene eseguito a ogni `SaveChanges`; le operazioni bulk (`ExecuteUpdateAsync`, `ExecuteDeleteAsync`) lo bypassano.

**Soft delete**

Implementa `ISoftDelete` (`IsDeleted`, `DeletedAt`, `DeletedBy`) e chiama `ApplySoftDeleteQueryFilter()` in `OnModelCreating` per nascondere le righe eliminate da ogni query:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    // ... la tua configurazione ...
    modelBuilder.ApplySoftDeleteQueryFilter();
}
```

`DeleteAsync`, `DeleteByIdAsync`, `DeleteRangeAsync` e `ExecuteDeleteAsync` marcano quindi le righe come eliminate (vengono scritte solo le colonne del soft delete; `DeletedBy` è valorizzato quando è registrato un `ICurrentUserProvider`). Le entità che non implementano `ISoftDelete` vengono comunque eliminate fisicamente, e puoi disattivare il soft delete globalmente con `options.SoftDeleteEnabled = false`.

```csharp
await repository.DeleteByIdAsync(id);              // eliminazione logica
await repository.RestoreAsync(id);                 // azzera IsDeleted / DeletedAt / DeletedBy
await repository.HardDeleteByIdAsync(id);          // eliminazione fisica, sempre

var everything = await repository.IncludingDeleted().GetAllAsync();   // incluse le righe eliminate
```

Le eliminazioni fatte direttamente sul `DbContext` (`Remove`) non vengono convertite: solo il repository applica il soft delete.

`ApplySoftDeleteQueryFilter()` registra un filtro con nome, `SoftDelete`, e `IncludingDeleted()` ignora solo quello: gli altri filtri di query, per esempio l'isolamento per tenant, restano attivi. Un filtro già dichiarato senza nome sulla stessa entità viene conservato (con il nome `Entity`); i filtri dichiarati dopo la chiamata devono avere un nome, perché EF Core non ammette filtri con e senza nome sulla stessa entità. Se invece nascondi le righe eliminate con un filtro tuo, `IncludingDeleted()` non lo ignora. `DisableQueryFilters()` in una specification, e `IgnoreQueryFilters()` senza argomenti, continuano a ignorare **tutti** i filtri.

**Concorrenza ottimistica**

Implementa `IConcurrencyAware` (un `byte[] RowVersion`) e chiama `ApplyConcurrencyTokens()` in `OnModelCreating`. Ogni update e delete controlla allora il token, e un'entità non aggiornata fa lanciare a EF Core una `DbUpdateConcurrencyException`, che il repository non avvolge:

```csharp
try
{
    await repository.UpdateAsync(person);
}
catch (DbUpdateConcurrencyException)
{
    // qualcun altro ha modificato la riga: ricaricala e decidi come fare il merge
    var current = await repository.GetByIdAsync(person.Id);
}
```

SQL Server genera da solo il valore `rowversion`; con i provider privi di row version nativa (SQLite, in-memory) devono cambiare il token a ogni update l'applicazione, un trigger o un interceptor.

**Specification (facoltativo)**

Lo specification pattern è una funzione opt-in: per impostazione predefinita non viene registrato né richiesto nulla, e `IRepository<TEntity, TKey>` non ha membri legati alle specification. Se preferisci i parametri `filter`/`includes`/`orderBy` dei metodi del repository, ignora questa sezione.

Per usarlo, abilitalo esplicitamente e inietta `ISpecificationRepository<TEntity, TKey>` dove ti serve (estende `IRepository<TEntity, TKey>`, quindi tutto quanto descritto sopra funziona anche su di esso):

```csharp
builder.Services.AddGenericRepository<MyDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddSpecificationSupport();   // opt-in: registra ISpecificationRepository<,>
```

`AddSpecificationSupport()` richiede `AddGenericRepository` (o la tua registrazione del `DbContext`). Senza questa chiamata `ISpecificationRepository<,>` non può essere risolto e il resto della libreria non cambia. Fuori dalla dependency injection, crea `new SpecificationRepository<TEntity, TKey>(dbContext)` al posto di `Repository<TEntity, TKey>`. La scelta si fa per singolo consumer: i servizi che non usano le specification continuano a iniettare `IRepository<TEntity, TKey>`.

Una specification incapsula una query in una classe riutilizzabile e testabile: filtri (combinati in AND), include, ordinamenti multipli, paginazione e opzioni di query.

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

        // Facoltativo: EnableTracking(); EnableSplitQuery(); DisableQueryFilters();
    }
}

var spec = new ActiveAdultsSpecification(page: 1, size: 20);

// repository è un ISpecificationRepository<Person, int>
IReadOnlyList<Person> people = await repository.GetAllAsync(spec);
Person? first = await repository.FirstOrDefaultAsync(spec);     // la paginazione viene ignorata
int count = await repository.CountAsync(spec);                   // vengono usati solo i filtri
bool any = await repository.AnyAsync(spec);
PaginatedResult<Person> page = await repository.GetPagedAsync(spec);   // richiede Paginate(...)
```

Senza un ordinamento esplicito, le specification paginate sono ordinate per `Id`. `EnableSplitQuery` ha effetto solo con i provider relazionali.

**Lock pessimistico**

Quando un controllo ottimistico non basta, blocca la riga per la durata di una transazione. `GetByIdForUpdateAsync` legge l'entità e la blocca (`UPDLOCK, ROWLOCK` su SQL Server, `FOR UPDATE` su PostgreSQL e MySQL; solo SQL Server è coperto dai test di integrazione, la sintassi di PostgreSQL e MySQL non è testata); le altre transazioni che provano ad aggiornarla o a bloccarla attendono la fine della tua. Richiede una transazione attiva e restituisce un'entità tracciata:

```csharp
await unitOfWork.ExecuteInTransactionAsync(async ct =>
{
    var account = await accounts.GetByIdForUpdateAsync(id, ct);
    account!.Balance -= amount;

    await unitOfWork.SaveChangesAsync(ct);   // usa AutoSave = false, oppure chiama repository.UpdateAsync
}, cancellationToken);
```

Lancia `InvalidOperationException` fuori da una transazione e `NotSupportedException` con i provider che non hanno una sintassi di lock sulle righe (SQLite, in-memory); sono supportate solo le chiavi primarie a colonna singola. Tieni brevi queste transazioni: quelle lunghe bloccano gli altri scrittori e possono causare deadlock. Un'entità già tracciata dal contesto viene ricaricata con i valori bloccati, a meno che abbia modifiche in sospeso, che restano.

**Unit of work e transazioni**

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

Con `AutoSave = false`, chiama `unitOfWork.SaveChangesAsync()` per salvare in un colpo solo le modifiche in sospeso.

Quando il provider ritenta in caso di errori transitori (`EnableRetryOnFailure`), l'intera azione viene rieseguita con il change tracker svuotato. Leggi le entità **dentro** l'azione, e salva o scarta le modifiche in sospeso prima di chiamare `ExecuteInTransactionAsync`: altrimenti lancia `InvalidOperationException`.

**Note sul comportamento**

- I metodi di lettura usano query senza tracking. Passa `asTracking: true` a `GetAllAsync`, `GetPagedAsync`, `FirstOrDefaultAsync` o `GetByIdAsync` per ottenere entità tracciate che puoi modificare e salvare con `IUnitOfWork.SaveChangesAsync`.
- `GetPagedAsync` e `GetAllPagingAsync` sono lo stesso metodo con due nomi; entrambi sono supportati.
- `IRepository<TEntity, TKey>` ha ricevuto molti membri nella versione 1.1 (senza implementazione di default): se lo implementi tu, per esempio in un fake scritto a mano, devi implementare anche i nuovi membri. Le librerie di mocking non sono interessate.
- Le entità create e aggiornate non vengono più scollegate dopo il salvataggio, quindi i valori generati dal database sono disponibili sull'istanza e il contesto mantiene il normale change tracking.
- Poiché le entità create restano tracciate, aggiornare un'istanza diversa con la stessa chiave nello stesso contesto lancia un'eccezione; riusa l'istanza tracciata oppure svuota il change tracker (uno scope per richiesta evita il problema).
- Le eccezioni di EF Core (`DbUpdateException`, `DbUpdateConcurrencyException`) vengono propagate così come sono, invece di essere avvolte in `InvalidOperationException` come nelle versioni precedenti.
- `DeleteByIdAsync`, `HardDeleteByIdAsync` e `RestoreAsync` non caricano l'entità, salvo quando il salvataggio automatico è disattivato, l'entità ha un token di concorrenza o filtri di query oltre al soft delete, oppure l'id è il valore predefinito. Lanciano `DbUpdateConcurrencyException` quando nessuna riga visibile ha quell'id.

**Chiavi composite**

Le chiavi primarie composite non sono supportate: `IEntity<TKey>` espone un solo `Id` e ogni metodo che lavora per chiave si basa su di esso. Questi metodi non si possono usare con entità a chiave composita: `GetByIdAsync`, `GetByIdsAsync`, `ExistsAsync`, `DeleteByIdAsync`, `HardDeleteByIdAsync`, `RestoreAsync`, `AddOrUpdateAsync` e `GetByIdForUpdateAsync`. Anche l'ordinamento di default per `Id` usato dalla paginazione (`GetAllPagingAsync`, `GetPagedAsync`) non è disponibile: passa sempre un `orderBy` esplicito, oppure ordina tu la specification.

I metodi che non cercano le entità per chiave funzionano normalmente, per esempio `GetAllAsync` e `FirstOrDefaultAsync` con un filtro, `CountAsync`, `AnyAsync`, `GetProjectedAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync`, i metodi `*Range`, `ExecuteUpdateAsync`, `ExecuteDeleteAsync` e le specification. Nota che l'entità deve comunque implementare `IEntity<TKey>` per essere usata con il repository: per un'entità a chiave composita la proprietà `Id` dovrebbe essere un segnaposto `[NotMapped]` e non deve mai finire in una query (per questo i metodi per chiave e l'ordinamento di default della paginazione falliscono). Per le tabelle con chiave composita di solito è più semplice interrogarle e modificarle direttamente tramite il `DbContext`. Questi limiti non sono stati provati con un vero modello a chiave composita.

**Migrazione**

`AddRepositoryRegistration<TDbContext>()` è obsoleto: sostituiscilo con `AddGenericRepository<TDbContext>()`. A differenza del vecchio metodo, registra `DbContext` come la stessa istanza di `TDbContext`.

**Test**

I test usano xUnit v3. Eseguili con:

```shell
dotnet run --project tests/ClassLibrary.EFCore.Tests
```

I test di integrazione (`tests/ClassLibrary.EFCore.IntegrationTests`) girano su un vero SQL Server: row version, lock sulle righe, operazioni bulk, soft delete, transazioni e specification. Creano ed eliminano un database con nome univoco sul server indicato, e vengono saltati se non è configurata nessuna connection string. La si fornisce, in ordine di precedenza, con:

- la variabile d'ambiente `EFCORE_TESTS_SQLSERVER` (in CI, un secret del repository con lo stesso nome);
- un file `appsettings.IntegrationTests.json` escluso da git accanto al progetto (copia `appsettings.IntegrationTests.json.example` e modifica il valore di `ConnectionStrings:SqlServer`).

Il login deve avere i permessi per creare ed eliminare database.

```shell
dotnet run --project tests/ClassLibrary.EFCore.IntegrationTests
```

**Contribuire**

Il progetto è in continua evoluzione. I contributi sono benvenuti: apri pure una issue o invia una pull request sul branch `main`.

## Licenza

Questo progetto è distribuito con licenza MIT: vedi il file [LICENSE](LICENSE) per i dettagli.

## Lascia una stella

Se trovi utile questo progetto, lascia una ⭐ su GitHub per sostenerlo.
