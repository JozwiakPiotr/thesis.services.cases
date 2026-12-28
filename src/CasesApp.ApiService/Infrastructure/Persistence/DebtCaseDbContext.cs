using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.Dialer.Domain;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Infrastructure.Persistence;

public sealed class DebtCaseDbContext(DbContextOptions<DebtCaseDbContext> options)
    : DbContext(options)
{
    public DbSet<DebtCase> DebtCases => Set<DebtCase>();
    public DbSet<CommissionInvoice> CommissionInvoices => Set<CommissionInvoice>();
    public DbSet<Negotiator> Negotiators => Set<Negotiator>();
    public DbSet<DialerCall> DialerCalls => Set<DialerCall>();
    public DbSet<DialerQueueEntry> DialerQueueEntries => Set<DialerQueueEntry>();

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
            .IsConcurrencyToken()
            .IsRequired();
        entity.Property(debtCase => debtCase.OperationalStatus)
            .HasConversion<int>()
            .IsRequired();
        entity.Property(debtCase => debtCase.ClosureReason)
            .HasConversion<int?>();
        entity.HasIndex(debtCase => new { debtCase.LifecycleStatus, debtCase.ActivatedAt });
        entity.Property(debtCase => debtCase.NegotiatorId)
            .HasMaxLength(200);
        entity.HasOne<Negotiator>()
            .WithMany()
            .HasForeignKey(debtCase => debtCase.NegotiatorId)
            .OnDelete(DeleteBehavior.Restrict);

        var negotiator = modelBuilder.Entity<Negotiator>();
        negotiator.ToTable("negotiators", table =>
            table.HasCheckConstraint(
                "CK_negotiators_availability",
                "\"Availability\" IN (0, 1)"));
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
        negotiator.Property(item => item.Availability)
            .HasConversion<int>()
            .IsConcurrencyToken()
            .IsRequired();

        var call = modelBuilder.Entity<DialerCall>();
        call.ToTable("dialer_calls", table =>
        {
            table.HasCheckConstraint(
                "CK_dialer_calls_end_after_start",
                "\"EndedAt\" IS NULL OR \"EndedAt\" > \"StartedAt\"");
            table.HasCheckConstraint(
                "CK_dialer_calls_promise_outcome",
                "\"PaymentPromiseOutcome\" IS NULL OR \"PaymentPromiseOutcome\" IN (0, 1, 2)");
            table.HasCheckConstraint(
                "CK_dialer_calls_promise_details",
                "(\"EndedAt\" IS NULL AND \"ContactMade\" IS NULL AND \"PaymentPromiseMade\" IS NULL AND \"PaymentPromiseDueDate\" IS NULL AND \"PaymentPromiseOutcome\" IS NULL) OR "
                + "(\"EndedAt\" IS NOT NULL AND \"ContactMade\" IS NOT NULL AND \"PaymentPromiseMade\" = FALSE AND \"PaymentPromiseDueDate\" IS NULL AND \"PaymentPromiseOutcome\" IS NULL) OR "
                + "(\"EndedAt\" IS NOT NULL AND \"ContactMade\" = TRUE AND \"PaymentPromiseMade\" = TRUE AND \"PaymentPromiseDueDate\" IS NOT NULL AND \"PaymentPromiseOutcome\" IS NOT NULL)");
        });
        call.HasKey(item => item.Id);
        call.Property(item => item.Id).ValueGeneratedNever();
        call.Property(item => item.NegotiatorId)
            .HasMaxLength(200)
            .IsRequired();
        call.Property(item => item.StartedAt).IsRequired();
        call.Property(item => item.PaymentPromiseOutcome)
            .HasConversion<int?>();
        call.Property(item => item.Notes).HasMaxLength(4000);
        call.HasIndex(item => item.NegotiatorId)
            .IsUnique()
            .HasFilter("\"EndedAt\" IS NULL");
        call.HasIndex(item => item.DebtCaseId);
        call.HasOne<Negotiator>()
            .WithMany()
            .HasForeignKey(item => item.NegotiatorId)
            .OnDelete(DeleteBehavior.Restrict);
        call.HasOne(item => item.DebtCase)
            .WithMany()
            .HasForeignKey(item => item.DebtCaseId)
            .OnDelete(DeleteBehavior.Restrict);

        var queueEntry = modelBuilder.Entity<DialerQueueEntry>();
        queueEntry.ToTable("dialer_queue_entries");
        queueEntry.HasKey(item => item.Id);
        queueEntry.Property(item => item.Id).ValueGeneratedNever();
        queueEntry.Property(item => item.NegotiatorId)
            .HasMaxLength(200)
            .IsRequired();
        queueEntry.Property(item => item.AddedAt).IsRequired();
        queueEntry.HasIndex(item => new { item.NegotiatorId, item.DebtCaseId })
            .IsUnique();
        queueEntry.HasOne<Negotiator>()
            .WithMany()
            .HasForeignKey(item => item.NegotiatorId)
            .OnDelete(DeleteBehavior.Restrict);
        queueEntry.HasOne(item => item.DebtCase)
            .WithMany()
            .HasForeignKey(item => item.DebtCaseId)
            .OnDelete(DeleteBehavior.Restrict);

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

        var commissionInvoice = modelBuilder.Entity<CommissionInvoice>();
        commissionInvoice.ToTable("commission_invoices");
        commissionInvoice.HasKey(invoice => invoice.Id);
        commissionInvoice.Property(invoice => invoice.Id).ValueGeneratedNever();
        commissionInvoice.HasIndex(invoice => invoice.DebtCaseId).IsUnique();
        commissionInvoice.Property(invoice => invoice.Currency)
            .HasMaxLength(3)
            .IsRequired();
        commissionInvoice.Property(invoice => invoice.CalculationBasis)
            .HasConversion<int>()
            .IsRequired();
        commissionInvoice.Property(invoice => invoice.CommissionBase).HasPrecision(18, 2);
        commissionInvoice.Property(invoice => invoice.RatePercent).HasPrecision(5, 2);
        commissionInvoice.Property(invoice => invoice.CommissionAmount).HasPrecision(18, 2);
        commissionInvoice.Property(invoice => invoice.GeneratedAt).IsRequired();
        commissionInvoice.HasOne<DebtCase>()
            .WithMany()
            .HasForeignKey(invoice => invoice.DebtCaseId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
