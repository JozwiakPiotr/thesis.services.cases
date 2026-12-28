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
        decimal interestRate,
        InterestType interestType,
        DateOnly handoverDate,
        DateTimeOffset createdAt)
    {
        if (!Enum.IsDefined(interestType))
        {
            throw new ArgumentOutOfRangeException(nameof(interestType));
        }

        if (interestRate < 0 || interestRate > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(interestRate));
        }

        if (interestType == InterestType.None && interestRate != 0)
        {
            throw new ArgumentException(
                "The annual rate must be zero for accounts with no interest.",
                nameof(interestRate));
        }

        AccountId = accountId;
        CaseId = caseId;
        Currency = currency;
        PrincipalOriginal = principalOriginal;
        InterestAccrued = interestAccrued;
        AdditionalCosts = additionalCosts;
        InterestRate = interestRate;
        InterestType = interestType;
        HandoverDate = handoverDate;
        InterestLastCalculatedAt = new DateTimeOffset(
            handoverDate.ToDateTime(TimeOnly.MinValue),
            TimeSpan.Zero);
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
    public decimal InterestRate { get; private set; }
    public InterestType InterestType { get; private set; }
    public DateTimeOffset InterestLastCalculatedAt { get; private set; }
    public decimal InterestAccrualRemainder { get; private set; }
    public DateOnly HandoverDate { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Accrues simple interest on remaining principal using Actual/365 Fixed.
    /// Elapsed UTC time is measured in fractional days; each calculation rounds
    /// to currency cents away from zero and carries fractional cents forward.
    /// </summary>
    public decimal AccrueInterest(DateTimeOffset calculatedAt)
    {
        if (InterestType == InterestType.None || calculatedAt <= InterestLastCalculatedAt)
        {
            return 0;
        }

        var principalRemaining = PrincipalOriginal - PrincipalPaid;
        if (principalRemaining <= 0)
        {
            InterestAccrualRemainder = 0;
            InterestLastCalculatedAt = calculatedAt;
            return 0;
        }

        var elapsedDays =
            (calculatedAt - InterestLastCalculatedAt).Ticks / (decimal)TimeSpan.TicksPerDay;
        var unroundedInterest = principalRemaining
            * InterestRate
            * elapsedDays
            / (100m * 365m)
            + InterestAccrualRemainder;
        var interestToAccrue = decimal.Round(
            unroundedInterest,
            2,
            MidpointRounding.AwayFromZero);

        InterestAccrued += interestToAccrue;
        InterestAccrualRemainder = unroundedInterest - interestToAccrue;
        InterestLastCalculatedAt = calculatedAt;

        return interestToAccrue;
    }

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
        decimal interestRate,
        InterestType interestType,
        DateOnly handoverDate,
        DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            caseId,
            currency,
            principalOriginal,
            interestAccrued,
            additionalCosts,
            interestRate,
            interestType,
            handoverDate,
            createdAt);
}
