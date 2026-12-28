using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace PaymentsApp.ApiService.Features.CollectionEffectiveness;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/reports/collection-effectiveness",
                async Task<Results<Ok<CollectionEffectivenessReport>, BadRequest<string>>> (
                    DateOnly? from,
                    DateOnly? to,
                    PaymentsDbContext dbContext,
                    TimeProvider timeProvider,
                    CancellationToken cancellationToken) =>
                {
                    if (from is not null && to is not null && from > to)
                    {
                        return TypedResults.BadRequest(
                            "'from' must be on or before 'to'.");
                    }

                    return TypedResults.Ok(await GenerateReportAsync(
                        dbContext,
                        from,
                        to,
                        timeProvider.GetUtcNow(),
                        cancellationToken));
                })
            .WithName("GetCollectionEffectivenessReport")
            .WithSummary("Generates a collection-effectiveness report")
            .WithDescription(
                "Summarizes recorded account debt and persisted payments by currency. Effectiveness is collected amount divided by recorded principal, accrued interest, and additional costs. Optional inclusive date filters apply to payment dates only; the report contains no debtor or case identifiers.")
            .Produces<CollectionEffectivenessReport>(StatusCodes.Status200OK)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .RequireAuthorization("Managers");
    }

    internal static async Task<CollectionEffectivenessReport> GenerateReportAsync(
        PaymentsDbContext dbContext,
        DateOnly? from,
        DateOnly? to,
        DateTimeOffset generatedAt,
        CancellationToken cancellationToken)
    {
        var accountTotals = await dbContext.Accounts
            .AsNoTracking()
            .GroupBy(account => account.Currency)
            .Select(group => new CurrencyAccountAggregate(
                group.Key,
                group.Count(),
                group.Sum(account =>
                    account.PrincipalOriginal
                    + account.InterestAccrued
                    + account.AdditionalCosts)))
            .ToListAsync(cancellationToken);

        var payments = dbContext.Payments.AsNoTracking();
        if (from is not null)
        {
            var start = new DateTimeOffset(
                from.Value.ToDateTime(TimeOnly.MinValue),
                TimeSpan.Zero);
            payments = payments.Where(payment => payment.PaymentDate >= start);
        }

        if (to is not null && to.Value < DateOnly.MaxValue)
        {
            var endExclusive = new DateTimeOffset(
                to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue),
                TimeSpan.Zero);
            payments = payments.Where(payment => payment.PaymentDate < endExclusive);
        }

        var paymentTotals = await payments
            .Join(
                dbContext.Accounts.AsNoTracking(),
                payment => payment.AccountId,
                account => account.AccountId,
                (payment, account) => new
                {
                    account.Currency,
                    payment.AccountId,
                    payment.TotalAmount
                })
            .GroupBy(payment => payment.Currency)
            .Select(group => new CurrencyPaymentAggregate(
                group.Key,
                group.Select(payment => payment.AccountId).Distinct().Count(),
                group.Sum(payment => payment.TotalAmount)))
            .ToListAsync(cancellationToken);

        return CreateReport(from, to, accountTotals, paymentTotals, generatedAt);
    }

    internal static CollectionEffectivenessReport CreateReport(
        DateOnly? from,
        DateOnly? to,
        IReadOnlyList<CurrencyAccountAggregate> accountTotals,
        IReadOnlyList<CurrencyPaymentAggregate> paymentTotals,
        DateTimeOffset generatedAt)
    {
        var paymentsByCurrency = paymentTotals.ToDictionary(
            item => item.Currency,
            StringComparer.Ordinal);

        var currencies = accountTotals
            .Select(account =>
            {
                paymentsByCurrency.TryGetValue(account.Currency, out var payment);
                var collectedAmount = payment?.CollectedAmount ?? 0m;
                var effectivenessPercent = account.TotalDebtAmount == 0
                    ? 0m
                    : decimal.Round(
                        collectedAmount / account.TotalDebtAmount * 100m,
                        2,
                        MidpointRounding.AwayFromZero);

                return new CurrencyCollectionEffectiveness(
                    account.Currency,
                    account.AccountCount,
                    payment?.AccountsWithPayments ?? 0,
                    account.TotalDebtAmount,
                    collectedAmount,
                    effectivenessPercent);
            })
            .OrderBy(item => item.Currency, StringComparer.Ordinal)
            .ToArray();

        return new CollectionEffectivenessReport(from, to, generatedAt, currencies);
    }
}

internal sealed record CurrencyAccountAggregate(
    string Currency,
    int AccountCount,
    decimal TotalDebtAmount);

internal sealed record CurrencyPaymentAggregate(
    string Currency,
    int AccountsWithPayments,
    decimal CollectedAmount);

/// <summary>Collection totals generated from persisted financial accounts and payments.</summary>
public sealed record CollectionEffectivenessReport(
    DateOnly? From,
    DateOnly? To,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<CurrencyCollectionEffectiveness> Currencies);

/// <summary>Debt and payment aggregates for a single currency.</summary>
public sealed record CurrencyCollectionEffectiveness(
    string Currency,
    int AccountCount,
    int AccountsWithPayments,
    decimal TotalDebtAmount,
    decimal CollectedAmount,
    decimal EffectivenessPercent);
