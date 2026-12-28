using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace CasesApp.ApiService.Features.DebtCases.Import;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/cases/import",
                async Task<Results<Ok<CaseImportResponse>, BadRequest<CaseImportResponse>>> (
                    IFormFile file,
                    [FromServices] ICaseWorkbookImportService importer,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length == 0)
                    {
                        return TypedResults.BadRequest(new CaseImportResponse(
                            0, 0, [], "Choose a non-empty .xlsx workbook."));
                    }

                    if (file.Length > CaseWorkbookImportService.MaximumWorkbookBytes)
                    {
                        return TypedResults.BadRequest(new CaseImportResponse(
                            0, 0, [], "The workbook must be no larger than 5 MiB."));
                    }

                    if (!Path.GetExtension(file.FileName).Equals(
                            ".xlsx",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return TypedResults.BadRequest(new CaseImportResponse(
                            0, 0, [], "Only .xlsx workbooks are supported."));
                    }

                    await using var stream = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(stream, cancellationToken);
                    stream.Position = 0;

                    var outcome = await importer.ImportAsync(stream, cancellationToken);
                    return outcome.IsValidWorkbook
                        ? TypedResults.Ok(outcome.Response)
                        : TypedResults.BadRequest(outcome.Response);
                })
            .WithName("ImportCasesFromWorkbook")
            .WithSummary("Imports debt cases from an Excel workbook")
            .WithDescription(
                "Imports valid rows from a .xlsx workbook. The Cases worksheet must use the documented case column headers.")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<CaseImportResponse>(StatusCodes.Status200OK)
            .Produces<CaseImportResponse>(StatusCodes.Status400BadRequest)
            .DisableAntiforgery()
            .RequireAuthorization("Managers");
    }
}
