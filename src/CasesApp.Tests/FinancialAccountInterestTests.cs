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

    private static FinancialAccount CreateAccount(
        decimal principalOriginal,
        decimal interestRate,
        InterestType interestType) =>
        FinancialAccount.Create(
            Guid.NewGuid(),
            "PLN",
            principalOriginal,
            0,
            0,
            interestRate,
            interestType,
            new DateOnly(2026, 1, 1),
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
}
