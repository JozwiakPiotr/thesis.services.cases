namespace PaymentsApp.ApiService.Features.InterestAccrual;

public sealed class InterestAccrualOptions
{
    public const string SectionName = "InterestAccrual";

    /// <summary>Default annual percentage rate for new interest-bearing accounts.</summary>
    public decimal AnnualRatePercent { get; init; }
}
