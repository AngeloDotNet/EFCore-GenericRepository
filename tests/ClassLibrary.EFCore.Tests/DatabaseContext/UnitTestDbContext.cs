using Bogus;
using ClassLibrary.EFCore.Tests.Entities;
using Microsoft.EntityFrameworkCore;
using Person = ClassLibrary.EFCore.Tests.Entities.Person;

namespace ClassLibrary.EFCore.Tests.DatabaseContext;

public class UnitTestDbContext(DbContextOptions<UnitTestDbContext> options) : DbContext(options)
{
    public DbSet<Person> People { get; set; }
    public DbSet<Address> Addresses { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var fakerAddresses = new Faker<Address>("it")
            .RuleFor(x => x.Id, f => f.IndexFaker + 1)
            .RuleFor(x => x.City, f => f.Address.City())
            .RuleFor(x => x.PostalCode, f => f.Address.ZipCode())
            .RuleFor(x => x.Province, f => f.Address.State());

        var addresses = fakerAddresses.Generate(10);
        modelBuilder.Entity<Address>().HasData(addresses);

        var fakerPeople = new Faker<Person>("it")
            .RuleFor(x => x.Id, f => f.IndexFaker + 1)
            .RuleFor(x => x.Surname, f => f.Person.LastName)
            .RuleFor(x => x.Name, f => f.Person.FirstName)
            .RuleFor(d => d.AddressId, f => f.PickRandom(addresses).Id);

        var people = fakerPeople.Generate(10);
        modelBuilder.Entity<Person>().HasData(people);
    }
}