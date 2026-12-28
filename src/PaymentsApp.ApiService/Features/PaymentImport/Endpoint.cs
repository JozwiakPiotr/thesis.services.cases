using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace PaymentsApp.ApiService.Features.PaymentImport;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/payments/import",
                async Task<Results<Ok<PaymentImportResponse>, BadRequest<PaymentImportResponse>>> (
                    IFormFile file,
                    [FromServices] IPaymentWorkbookImportService importer,
                    CancellationToken cancellationToken) =>
                {
                    if (file.Length == 0)
                    {
                        return TypedResults.BadRequest(new PaymentImportResponse(
                            0, 0, 0, [], "Choose a non-empty .xlsx workbook."));
                    }

                    if (file.Length > PaymentWorkbookImportService.MaximumWorkbookBytes)
                    {
                        return TypedResults.BadRequest(new PaymentImportResponse(
                            0, 0, 0, [], "The workbook must be no larger than 5 MiB."));
                    }

                    if (!Path.GetExtension(file.FileName).Equals(
                            ".xlsx",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return TypedResults.BadRequest(new PaymentImportResponse(
                            0, 0, 0, [], "Only .xlsx workbooks are supported."));
                    }

                    await using var stream = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(stream, cancellationToken);
                    stream.Position = 0;

                    var outcome = await importer.ImportAsync(stream, cancellationToken);
                    return outcome.IsValidWorkbook
                        ? TypedResults.Ok(outcome.Response)
                        : TypedResults.BadRequest(outcome.Response);
                })
            .WithName("ImportPaymentsFromWorkbook")
            .WithSummary("Imports account payments from an Excel workbook")
            .WithDescription(
                "Imports each valid payment row independently. The Payments worksheet must use the documented payment column headers.")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<PaymentImportResponse>(StatusCodes.Status200OK)
            .Produces<PaymentImportResponse>(StatusCodes.Status400BadRequest)
            .DisableAntiforgery()
            .RequireAuthorization("Managers");
    }
}
