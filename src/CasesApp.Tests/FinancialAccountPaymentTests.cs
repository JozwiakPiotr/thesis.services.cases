using PaymentsApp.ApiService.Domain;

namespace CasesApp.Tests;

public sealed class FinancialAccountPaymentTests
{
    [Test]
    public void ApplyPayment_updates_each_explicit_balance_bucket()
    {
        var account = CreateAccount();

        account.ApplyPayment(23.50m, 8m, 10m, 5.50m);

        Assert.Multiple(() =>
        {
            Assert.That(account.PrincipalPaid, Is.EqualTo(8m));
            Assert.That(account.InterestPaid, Is.EqualTo(10m));
            Assert.That(account.AdditionalCostsPaid, Is.EqualTo(5.50m));
        });
    }

    [Test]
    public void ApplyPayment_rejects_an_allocation_exceeding_a_bucket_without_mutating_balances()
    {
        var account = CreateAccount();

        Assert.That(
            () => account.ApplyPayment(11m, 11m, 0m, 0m),
            Throws.InvalidOperationException);

        Assert.Multiple(() =>
        {
            Assert.That(account.PrincipalPaid, Is.Zero);
            Assert.That(account.InterestPaid, Is.Zero);
            Assert.That(account.AdditionalCostsPaid, Is.Zero);
        });
    }

    [Test]
    public void ApplyPayment_requires_allocations_to_sum_to_total()
    {
        var account = CreateAccount();

        Assert.That(
            () => account.ApplyPayment(12m, 10m, 1m, 0m),
            Throws.ArgumentException);
    }

    private static FinancialAccount CreateAccount() =>
        FinancialAccount.Create(
            Guid.NewGuid(),
            "PLN",
            10m,
            20m,
            30m,
            0m,
            InterestType.None,
            new DateOnly(2026, 1, 1),
            DateTimeOffset.UtcNow);
}
