using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Features.DebtCases.Import;

public interface ICaseWorkbookImportService
{
    Task<CaseImportOutcome> ImportAsync(Stream workbook, CancellationToken cancellationToken);
}

internal sealed class CaseWorkbookImportService(
    DebtCaseDbContext dbContext,
    WorkbookReader workbookReader) : ICaseWorkbookImportService
{
    public const long MaximumWorkbookBytes = 5 * 1024 * 1024;

    public async Task<CaseImportOutcome> ImportAsync(
        Stream workbook,
        CancellationToken cancellationToken)
    {
        var parsed = workbookReader.Read(workbook, cancellationToken);
        if (!parsed.IsValid)
        {
            return new CaseImportOutcome(
                false,
                new CaseImportResponse(0, 0, [], parsed.Error));
        }

        var validRows = parsed.Rows.Where(row => row.Case is not null).ToArray();
        var cases = validRows.Select(row =>
        {
            var item = row.Case!;
            return DebtCase.Create(
                Guid.NewGuid(),
                item.CreditorId,
                item.ExternalReferenceNumber,
                item.DocumentNumber,
                item.IssueDate,
                item.DueDate,
                new Debtor(
                    item.DebtorName,
                    item.TaxId,
                    [
                        new Address(
                            item.Country,
                            item.City,
                            item.PostalCode,
                            item.Street.Length == 0 ? null : item.Street,
                            item.BuildingNumber,
                            item.ApartmentNumber.Length == 0 ? null : item.ApartmentNumber)
                    ]));
        }).ToArray();

        if (cases.Length > 0)
        {
            await using var transaction = await dbContext.Database
                .BeginTransactionAsync(cancellationToken);
            await dbContext.DebtCases.AddRangeAsync(cases, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var caseNumbersByRow = validRows
            .Select((row, index) => (row.RowNumber, cases[index].CaseNumber))
            .ToDictionary(item => item.RowNumber, item => item.CaseNumber);
        var rowResults = parsed.Rows
            .Select(row => new CaseImportRowResult(
                row.RowNumber,
                row.Case is null ? null : caseNumbersByRow[row.RowNumber],
                row.Errors))
            .ToArray();

        return new CaseImportOutcome(
            true,
            new CaseImportResponse(
                parsed.Rows.Count,
                cases.Length,
                rowResults,
                cases.Length == parsed.Rows.Count
                    ? "All case rows were imported."
                    : cases.Length == 0
                        ? "No rows were imported; correct the reported row errors and upload again."
                        : "Valid rows were imported; review the reported row errors."));
    }
}

/// <summary>Contains the result of importing a case workbook.</summary>
public sealed record CaseImportResponse(
    int TotalRows,
    int ImportedRows,
    IReadOnlyList<CaseImportRowResult> Rows,
    string? Message);

/// <summary>Describes the import result and validation errors for one workbook row.</summary>
public sealed record CaseImportRowResult(
    int RowNumber,
    string? CaseNumber,
    IReadOnlyList<string> Errors);

public sealed record CaseImportOutcome(bool IsValidWorkbook, CaseImportResponse Response);
