using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace PaymentsApp.ApiService.Features.PaymentImport;

public interface IPaymentWorkbookImportService
{
    Task<PaymentImportOutcome> ImportAsync(Stream workbook, CancellationToken cancellationToken);
}

internal sealed class PaymentWorkbookImportService(
    PaymentsDbContext dbContext,
    WorkbookReader workbookReader,
    TimeProvider timeProvider,
    ILogger<PaymentWorkbookImportService> logger) : IPaymentWorkbookImportService
{
    public const long MaximumWorkbookBytes = 5 * 1024 * 1024;

    public async Task<PaymentImportOutcome> ImportAsync(
        Stream workbook,
        CancellationToken cancellationToken)
    {
        var parsed = workbookReader.Read(workbook, cancellationToken);
        if (!parsed.IsValid)
        {
            return new PaymentImportOutcome(
                false,
                new PaymentImportResponse(0, 0, 0, [], parsed.Error));
        }

        var rowResults = new List<PaymentImportRowResult>(parsed.Rows.Count);
        var importedRows = 0;
        var duplicateRows = 0;

        foreach (var row in parsed.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row.Payment is null)
            {
                rowResults.Add(new PaymentImportRowResult(
                    row.RowNumber,
                    "Failed",
                    null,
                    row.Errors));
                continue;
            }

            var result = await ImportRowAsync(row.RowNumber, row.Payment, cancellationToken);
            rowResults.Add(result);
            if (result.Status == "Imported")
            {
                importedRows++;
            }
            else if (result.Status == "Duplicate")
            {
                duplicateRows++;
            }
        }

        var failedRows = parsed.Rows.Count - importedRows - duplicateRows;
        var message = failedRows == 0 && duplicateRows == 0
            ? "All payment rows were imported."
            : $"Imported {importedRows} payment(s); {duplicateRows} duplicate(s) and {failedRows} failed row(s) were not imported.";

        return new PaymentImportOutcome(
            true,
            new PaymentImportResponse(
                parsed.Rows.Count,
                importedRows,
                duplicateRows,
                rowResults,
                message));
    }

    private async Task<PaymentImportRowResult> ImportRowAsync(
        int rowNumber,
        WorkbookPayment item,
        CancellationToken cancellationToken)
    {
        if (item.PaymentDate > timeProvider.GetUtcNow())
        {
            return Failed(rowNumber, "PaymentDate cannot be in the future.");
        }

        try
        {
            await using var transaction = await dbContext.Database
                .BeginTransactionAsync(cancellationToken);

            var account = await dbContext.Accounts.SingleOrDefaultAsync(
                account => account.CaseId == item.CaseId,
                cancellationToken);
            if (account is null)
            {
                return Failed(rowNumber, "No financial account exists for this CaseId.");
            }

            var duplicateExists = await dbContext.Payments.AnyAsync(
                payment => payment.AccountId == account.AccountId
                    && payment.ExternalId == item.ExternalId,
                cancellationToken);
            if (duplicateExists)
            {
                return Duplicate(rowNumber);
            }

            var previousPrincipalPaid = account.PrincipalPaid;
            var previousInterestPaid = account.InterestPaid;
            var previousAdditionalCostsPaid = account.AdditionalCostsPaid;

            try
            {
                account.ApplyPayment(
                    item.TotalAmount,
                    item.PrincipalAllocation,
                    item.InterestAllocation,
                    item.AdditionalCostsAllocation);
            }
            catch (ArgumentException)
            {
                return Failed(rowNumber, "Payment amounts and allocations are invalid.");
            }
            catch (InvalidOperationException)
            {
                return Failed(rowNumber, "An allocation exceeds the remaining account balance.");
            }

            var nextPrincipalPaid = account.PrincipalPaid;
            var nextInterestPaid = account.InterestPaid;
            var nextAdditionalCostsPaid = account.AdditionalCostsPaid;
            dbContext.Entry(account).State = EntityState.Detached;

            var accountUpdated = await dbContext.Accounts
                .Where(candidate => candidate.AccountId == account.AccountId
                    && candidate.PrincipalPaid == previousPrincipalPaid
                    && candidate.InterestPaid == previousInterestPaid
                    && candidate.AdditionalCostsPaid == previousAdditionalCostsPaid)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(candidate => candidate.PrincipalPaid, nextPrincipalPaid)
                        .SetProperty(candidate => candidate.InterestPaid, nextInterestPaid)
                        .SetProperty(candidate => candidate.AdditionalCostsPaid, nextAdditionalCostsPaid),
                    cancellationToken);
            if (accountUpdated == 0)
            {
                var concurrentDuplicate = await dbContext.Payments.AnyAsync(
                    payment => payment.AccountId == account.AccountId
                        && payment.ExternalId == item.ExternalId,
                    cancellationToken);
                if (concurrentDuplicate)
                {
                    return Duplicate(rowNumber);
                }

                return Failed(rowNumber, "The account changed during import; no payment was recorded.");
            }

            var payment = ManualPayment.Create(
                account.AccountId,
                item.ExternalId,
                item.PaymentDate,
                item.TotalAmount,
                item.PrincipalAllocation,
                item.InterestAllocation,
                item.AdditionalCostsAllocation,
                timeProvider.GetUtcNow());
            await dbContext.Payments.AddAsync(payment, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new PaymentImportRowResult(rowNumber, "Imported", payment.PaymentId, []);
        }
        catch (DbUpdateException exception) when (IsDuplicateExternalId(exception))
        {
            dbContext.ChangeTracker.Clear();
            return Duplicate(rowNumber);
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException
            and not OutOfMemoryException
            and not StackOverflowException)
        {
            logger.LogError(
                exception,
                "Failed to persist payment from workbook row {RowNumber}.",
                rowNumber);
            dbContext.ChangeTracker.Clear();
            return Failed(rowNumber, "The payment could not be confirmed; retrying with the same ExternalId is safe.");
        }
    }

    private static PaymentImportRowResult Failed(int rowNumber, string error) =>
        new(rowNumber, "Failed", null, [error]);

    private static PaymentImportRowResult Duplicate(int rowNumber) =>
        new(
            rowNumber,
            "Duplicate",
            null,
            ["A payment with this ExternalId already exists for the account."]);

    private static bool IsDuplicateExternalId(DbUpdateException exception)
    {
        for (var innerException = exception.InnerException;
             innerException is not null;
             innerException = innerException.InnerException)
        {
            if (innerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "ix_manual_payments_account_id_external_id"
                })
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Summary and per-row results from importing a payment workbook.</summary>
public sealed record PaymentImportResponse(
    int TotalRows,
    int ImportedRows,
    int DuplicateRows,
    IReadOnlyList<PaymentImportRowResult> Rows,
    string? Message);

/// <summary>Describes whether one workbook row was imported, duplicated, or rejected.</summary>
public sealed record PaymentImportRowResult(
    int RowNumber,
    string Status,
    Guid? PaymentId,
    IReadOnlyList<string> Errors);

/// <summary>Indicates whether the uploaded workbook itself could be processed.</summary>
public sealed record PaymentImportOutcome(
    bool IsValidWorkbook,
    PaymentImportResponse Response);
