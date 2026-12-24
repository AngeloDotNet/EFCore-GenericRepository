using ClassLibrary.EFCore.Interfaces;

namespace ClassLibrary.EFCore.Tests.Entities;

public class Person : IEntity<int>
{
    public int Id { get; set; }
    public string Surname { get; set; } = null!;
    public string Name { get; set; } = null!;
    public int AddressId { get; set; }
    public Address Address { get; set; } = default!;
}