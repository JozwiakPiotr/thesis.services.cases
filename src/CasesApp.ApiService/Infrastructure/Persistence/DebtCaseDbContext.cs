using CasesApp.ApiService.Domain;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Infrastructure.Persistence;

public sealed class DebtCaseDbContext(DbContextOptions<DebtCaseDbContext> options)
    : DbContext(options)
{
    public DbSet<DebtCase> DebtCases => Set<DebtCase>();
    public DbSet<Negotiator> Negotiators => Set<Negotiator>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<DebtCase>();

        entity.ToTable("debt_cases");
        entity.HasKey(debtCase => debtCase.Id);
        entity.Property(debtCase => debtCase.Id)
            .ValueGeneratedNever();
        entity.Property(debtCase => debtCase.CaseNumber)
            .HasMaxLength(200)
            .IsRequired();
        entity.Property(debtCase => debtCase.ExternalReferenceNumber).IsRequired();
        entity.Property(debtCase => debtCase.DocumentNumber).IsRequired();
        entity.Property(debtCase => debtCase.LifecycleStatus)
            .HasConversion<int>()
            .IsRequired();
        entity.Property(debtCase => debtCase.OperationalStatus)
            .HasConversion<int>()
            .IsRequired();
        entity.Property(debtCase => debtCase.NegotiatorId)
            .HasMaxLength(200);
        entity.HasOne<Negotiator>()
            .WithMany()
            .HasForeignKey(debtCase => debtCase.NegotiatorId)
            .OnDelete(DeleteBehavior.Restrict);

        var negotiator = modelBuilder.Entity<Negotiator>();
        negotiator.ToTable("negotiators");
        negotiator.HasKey(item => item.KeycloakUserId);
        negotiator.Property(item => item.KeycloakUserId)
            .HasMaxLength(200)
            .ValueGeneratedNever();
        negotiator.Property(item => item.Username)
            .HasMaxLength(200)
            .IsRequired();
        negotiator.Property(item => item.FirstName)
            .HasMaxLength(200)
            .IsRequired();
        negotiator.Property(item => item.LastName)
            .HasMaxLength(200)
            .IsRequired();
        negotiator.Property(item => item.IsActive).IsRequired();
        negotiator.Property(item => item.LastSynchronizedAt).IsRequired();

        entity.OwnsOne(debtCase => debtCase.Debtor, debtor =>
        {
            debtor.ToTable("debtors");
            debtor.HasKey(item => item.Id);
            debtor.OwnsMany(item => item.Addresses, address =>
            {
                address.ToTable("addresses");
                address.HasKey(item => item.Id);
            });
        });
    }
}
