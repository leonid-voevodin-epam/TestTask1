using MeterReadings.Server.DB.EF.Models;
using Microsoft.EntityFrameworkCore;

namespace MeterReadings.Server.DB.EF;

internal class MeterReadingsContext : DbContext
{
    public MeterReadingsContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<Account> Accounts { get; set; }
    public DbSet<MeterReading> MeterReadings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<MeterReading>()
            .HasKey(r => new { r.AccountId, r.ReadAt, r.Value });

        modelBuilder
            .Entity<Account>()
            .HasKey(a => a.Id);

        modelBuilder
            .Entity<Account>()
            .Property(a => a.Id)
            .ValueGeneratedNever();

        modelBuilder
            .Entity<Account>()
            .Property(a => a.FirstName)
            .HasMaxLength(100);

        modelBuilder
            .Entity<Account>()
            .Property(a => a.LastName)
            .HasMaxLength(100);

        base.OnModelCreating(modelBuilder);
    }
}
