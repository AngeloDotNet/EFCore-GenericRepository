namespace ClassLibrary.EFCore.Tests.Entities;

public class Address
{
    public int Id { get; set; }
    public string City { get; set; } = null!;
    public string PostalCode { get; set; } = null!;
    public string Province { get; set; } = null!;
}