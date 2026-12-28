using System.Text.Json;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Features.Accounts;

namespace CasesApp.Tests;

public sealed class AccountBalanceResponseTests
{
    [Test]
    public void BalanceJsonIncludesFullAccountAndCollectedTotals()
    {
        var account = FinancialAccount.Create(
            Guid.NewGuid(),
            "EUR",
            principalOriginal: 100,
            interestAccrued: 20,
            additionalCosts: 30,
            interestRate: 0,
            interestType: InterestType.None,
            handoverDate: new DateOnly(2026, 1, 1),
            createdAt: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        account.ApplyPayment(
            totalAmount: 45,
            principalAllocation: 10,
            interestAllocation: 20,
            additionalCostsAllocation: 15);

        var response = Endpoint.ToBalanceResponse(account);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(
            response,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var json = document.RootElement;

        Assert.That(json.GetProperty("totalOriginal").GetDecimal(), Is.EqualTo(150));
        Assert.That(json.GetProperty("totalPaid").GetDecimal(), Is.EqualTo(45));
        Assert.That(json.GetProperty("totalRemaining").GetDecimal(), Is.EqualTo(105));
    }
}
