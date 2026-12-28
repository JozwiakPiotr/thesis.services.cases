using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;

namespace PaymentsApp.ApiService.Infrastructure.Persistence;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options)
    : DbContext(options)
{
    public DbSet<FinancialAccount> Accounts => Set<FinancialAccount>();
    public DbSet<ManualPayment> Payments => Set<ManualPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<FinancialAccount>();

        entity.ToTable("financial_accounts", table =>
        {
            table.HasCheckConstraint(
                "CK_financial_accounts_interest_type",
                "\"InterestType\" IN (0, 1, 2)");
            table.HasCheckConstraint(
                "CK_financial_accounts_interest_rate",
                "\"InterestRate\" >= 0 AND \"InterestRate\" <= 1000");
        });
        entity.HasKey(account => account.AccountId);
        entity.HasIndex(account => account.CaseId).IsUnique();
        entity.Property(account => account.Currency)
            .HasMaxLength(3)
            .IsRequired();
        entity.Property(account => account.PrincipalOriginal).HasPrecision(18, 2);
        entity.Property(account => account.PrincipalPaid).HasPrecision(18, 2);
        entity.Property(account => account.InterestAccrued).HasPrecision(18, 2);
        entity.Property(account => account.InterestPaid).HasPrecision(18, 2);
        entity.Property(account => account.AdditionalCosts).HasPrecision(18, 2);
        entity.Property(account => account.AdditionalCostsPaid).HasPrecision(18, 2);
        entity.Property(account => account.InterestRate).HasPrecision(9, 6);
        entity.Property(account => account.InterestType)
            .HasConversion<int>()
            .IsRequired();
        entity.Property(account => account.InterestLastCalculatedAt).IsRequired();
        entity.Property(account => account.InterestAccrualRemainder).HasPrecision(18, 8);

        var payment = modelBuilder.Entity<ManualPayment>();

        payment.ToTable("manual_payments");
        payment.HasKey(item => item.PaymentId);
        payment.Property(item => item.ExternalId)
            .HasMaxLength(128)
            .IsRequired();
        payment.Property(item => item.TotalAmount).HasPrecision(18, 2);
        payment.Property(item => item.PrincipalAllocation).HasPrecision(18, 2);
        payment.Property(item => item.InterestAllocation).HasPrecision(18, 2);
        payment.Property(item => item.AdditionalCostsAllocation).HasPrecision(18, 2);
        payment.HasIndex(item => new { item.AccountId, item.ExternalId })
            .IsUnique()
            .HasDatabaseName("ix_manual_payments_account_id_external_id");
        payment.HasOne<FinancialAccount>()
            .WithMany()
            .HasForeignKey(item => item.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
