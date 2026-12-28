namespace PaymentsApp.ApiService.Domain;

public sealed class FinancialAccount
{
    private FinancialAccount()
    {
    }

    private FinancialAccount(
        Guid accountId,
        Guid caseId,
        string currency,
        decimal principalOriginal,
        decimal interestAccrued,
        decimal additionalCosts,
        DateOnly handoverDate,
        DateTimeOffset createdAt)
    {
        AccountId = accountId;
        CaseId = caseId;
        Currency = currency;
        PrincipalOriginal = principalOriginal;
        InterestAccrued = interestAccrued;
        AdditionalCosts = additionalCosts;
        HandoverDate = handoverDate;
        CreatedAt = createdAt;
    }

    public Guid AccountId { get; private set; }
    public Guid CaseId { get; private set; }
    public string Currency { get; private set; } = null!;
    public decimal PrincipalOriginal { get; private set; }
    public decimal PrincipalPaid { get; private set; }
    public decimal InterestAccrued { get; private set; }
    public decimal InterestPaid { get; private set; }
    public decimal AdditionalCosts { get; private set; }
    public decimal AdditionalCostsPaid { get; private set; }
    public DateOnly HandoverDate { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void ApplyPayment(
        decimal totalAmount,
        decimal principalAllocation,
        decimal interestAllocation,
        decimal additionalCostsAllocation)
    {
        if (totalAmount <= 0
            || principalAllocation < 0
            || interestAllocation < 0
            || additionalCostsAllocation < 0
            || principalAllocation + interestAllocation + additionalCostsAllocation != totalAmount)
        {
            throw new ArgumentException("Payment allocations must be non-negative and sum to the total amount.");
        }

        if (principalAllocation > PrincipalOriginal - PrincipalPaid
            || interestAllocation > InterestAccrued - InterestPaid
            || additionalCostsAllocation > AdditionalCosts - AdditionalCostsPaid)
        {
            throw new InvalidOperationException(
                "Payment allocations cannot exceed the remaining balance in each account bucket.");
        }

        PrincipalPaid += principalAllocation;
        InterestPaid += interestAllocation;
        AdditionalCostsPaid += additionalCostsAllocation;
    }

    public static FinancialAccount Create(
        Guid caseId,
        string currency,
        decimal principalOriginal,
        decimal interestAccrued,
        decimal additionalCosts,
        DateOnly handoverDate,
        DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            caseId,
            currency,
            principalOriginal,
            interestAccrued,
            additionalCosts,
            handoverDate,
            createdAt);
}
