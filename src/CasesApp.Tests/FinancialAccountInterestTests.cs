using PaymentsApp.ApiService.Domain;

namespace CasesApp.Tests;

public sealed class FinancialAccountInterestTests
{
    [Test]
    public void AccrueInterest_UsesAnnualRateAndPreservesFractionalCents()
    {
        var account = CreateAccount(
            principalOriginal: 1000,
            interestRate: 10,
            interestType: InterestType.Statutory);
        var firstCalculation = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        var secondCalculation = firstCalculation.AddDays(1);

        Assert.That(account.AccrueInterest(firstCalculation), Is.EqualTo(0.27m));
        Assert.That(account.AccrueInterest(firstCalculation), Is.Zero);
        Assert.That(account.AccrueInterest(secondCalculation), Is.EqualTo(0.28m));
        Assert.That(account.InterestAccrued, Is.EqualTo(0.55m));
    }

    [Test]
    public void AccrueInterest_DoesNotAccrueWithoutInterestOrAfterPrincipalIsPaid()
    {
        var noInterestAccount = CreateAccount(
            principalOriginal: 1000,
            interestRate: 0,
            interestType: InterestType.None);
        var interestBearingAccount = CreateAccount(
            principalOriginal: 1000,
            interestRate: 10,
            interestType: InterestType.Contractual);
        interestBearingAccount.ApplyPayment(1000, 1000, 0, 0);
        var calculatedAt = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.That(noInterestAccount.AccrueInterest(calculatedAt), Is.Zero);
        Assert.That(interestBearingAccount.AccrueInterest(calculatedAt), Is.Zero);
        Assert.That(interestBearingAccount.InterestAccrued, Is.Zero);
    }

    [Test]
    public void AccrueInterest_UsesOnlyRemainingPrincipalAndDoesNotCompoundAccruedInterest()
    {
        var account = CreateAccount(
            principalOriginal: 1000,
            interestAccrued: 500,
            interestRate: 36.5m,
            interestType: InterestType.Contractual);

        Assert.That(
            account.AccrueInterest(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero)),
            Is.EqualTo(1m));
        account.ApplyPayment(400m, 400m, 0m, 0m);

        Assert.That(
            account.AccrueInterest(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero)),
            Is.EqualTo(0.6m));
        account.ApplyPayment(600m, 600m, 0m, 0m);

        Assert.Multiple(() =>
        {
            Assert.That(
                account.AccrueInterest(new DateTimeOffset(2026, 1, 4, 0, 0, 0, TimeSpan.Zero)),
                Is.Zero);
            Assert.That(account.InterestAccrued, Is.EqualTo(501.6m));
            Assert.That(account.PrincipalPaid, Is.EqualTo(account.PrincipalOriginal));
        });
    }

    [Test]
    public void AccrueInterest_AllowsZeroConfiguredRateForAnInterestBearingAccount()
    {
        var account = CreateAccount(
            principalOriginal: 1000,
            interestRate: 0,
            interestType: InterestType.Contractual);
        var calculatedAt = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.That(account.AccrueInterest(calculatedAt), Is.Zero);
        Assert.That(account.InterestLastCalculatedAt, Is.EqualTo(calculatedAt));
    }

    private static FinancialAccount CreateAccount(
        decimal principalOriginal,
        decimal interestRate,
        InterestType interestType,
        decimal interestAccrued = 0) =>
        FinancialAccount.Create(
            Guid.NewGuid(),
            "PLN",
            principalOriginal,
            interestAccrued,
            0,
            interestRate,
            interestType,
            new DateOnly(2026, 1, 1),
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
}
