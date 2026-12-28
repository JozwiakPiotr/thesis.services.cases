namespace CasesApp.ApiService.Domain;

public enum CommissionCalculationBasis
{
    FullAccountAmount,
    CollectedPayments
}

public sealed class CommissionInvoice
{
    private CommissionInvoice()
    {
    }

    private CommissionInvoice(
        Guid id,
        Guid debtCaseId,
        string currency,
        CommissionCalculationBasis calculationBasis,
        decimal commissionBase,
        decimal ratePercent,
        decimal commissionAmount,
        DateTimeOffset generatedAt)
    {
        Id = id;
        DebtCaseId = debtCaseId;
        Currency = currency;
        CalculationBasis = calculationBasis;
        CommissionBase = commissionBase;
        RatePercent = ratePercent;
        CommissionAmount = commissionAmount;
        GeneratedAt = generatedAt;
    }

    public Guid Id { get; private set; }
    public Guid DebtCaseId { get; private set; }
    public string Currency { get; private set; } = null!;
    public CommissionCalculationBasis CalculationBasis { get; private set; }
    public decimal CommissionBase { get; private set; }
    public decimal RatePercent { get; private set; }
    public decimal CommissionAmount { get; private set; }
    public DateTimeOffset GeneratedAt { get; private set; }

    public static CommissionInvoice Create(
        Guid debtCaseId,
        string currency,
        CommissionCalculationBasis calculationBasis,
        decimal commissionBase,
        decimal ratePercent,
        DateTimeOffset generatedAt)
    {
        if (debtCaseId == Guid.Empty)
        {
            throw new ArgumentException("A debt case ID is required.", nameof(debtCaseId));
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
        {
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        }

        if (!Enum.IsDefined(calculationBasis))
        {
            throw new ArgumentOutOfRangeException(nameof(calculationBasis));
        }

        if (commissionBase < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(commissionBase));
        }

        if (ratePercent < 0 || ratePercent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(ratePercent));
        }

        var amount = decimal.Round(
            commissionBase * ratePercent / 100m,
            2,
            MidpointRounding.AwayFromZero);

        return new CommissionInvoice(
            Guid.NewGuid(),
            debtCaseId,
            currency,
            calculationBasis,
            commissionBase,
            ratePercent,
            amount,
            generatedAt);
    }
}
