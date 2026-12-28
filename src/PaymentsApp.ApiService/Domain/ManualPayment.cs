namespace PaymentsApp.ApiService.Domain;

public sealed class ManualPayment
{
    private ManualPayment()
    {
    }

    private ManualPayment(
        Guid paymentId,
        Guid accountId,
        string externalId,
        DateTimeOffset paymentDate,
        decimal totalAmount,
        decimal principalAllocation,
        decimal interestAllocation,
        decimal additionalCostsAllocation,
        DateTimeOffset recordedAt)
    {
        PaymentId = paymentId;
        AccountId = accountId;
        ExternalId = externalId;
        PaymentDate = paymentDate;
        TotalAmount = totalAmount;
        PrincipalAllocation = principalAllocation;
        InterestAllocation = interestAllocation;
        AdditionalCostsAllocation = additionalCostsAllocation;
        RecordedAt = recordedAt;
    }

    public Guid PaymentId { get; private set; }
    public Guid AccountId { get; private set; }
    public string ExternalId { get; private set; } = null!;
    public DateTimeOffset PaymentDate { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal PrincipalAllocation { get; private set; }
    public decimal InterestAllocation { get; private set; }
    public decimal AdditionalCostsAllocation { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    public static ManualPayment Create(
        Guid accountId,
        string externalId,
        DateTimeOffset paymentDate,
        decimal totalAmount,
        decimal principalAllocation,
        decimal interestAllocation,
        decimal additionalCostsAllocation,
        DateTimeOffset recordedAt) =>
        new(
            Guid.NewGuid(),
            accountId,
            externalId,
            paymentDate,
            totalAmount,
            principalAllocation,
            interestAllocation,
            additionalCostsAllocation,
            recordedAt);
}
