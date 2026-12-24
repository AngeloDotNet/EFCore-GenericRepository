using ClassLibrary.EFCore.Extensions;
using ClassLibrary.EFCore.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ClassLibrary.EFCore.IntegrationTests;

/// <summary>
/// Uses every library feature: row version, soft delete and audit.
/// </summary>
public class Account : IEntity<int>, IConcurrencyAware, ISoftDelete, IAuditable
{
    public int Id { get; set; }
    public string Owner { get; set; } = null!;
    public decimal Balance { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public class Department : IEntity<int>
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public List<Employee> Employees { get; set; } = [];
}

public class Employee : IEntity<int>
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public int Salary { get; set; }
    public DateTime HiredOn { get; set; }
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
}

public class IntegrationDbContext(DbContextOptions<IntegrationDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts { get; set; }
    public DbSet<Department> Departments { get; set; }
    public DbSet<Employee> Employees { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>().Property(a => a.Id).ValueGeneratedNever();
        modelBuilder.Entity<Account>().Property(a => a.Balance).HasPrecision(18, 2);
        modelBuilder.Entity<Department>().Property(d => d.Id).ValueGeneratedNever();
        modelBuilder.Entity<Employee>().Property(e => e.Id).ValueGeneratedNever();

        modelBuilder.ApplySoftDeleteQueryFilter();
        modelBuilder.ApplyConcurrencyTokens();
    }
}
