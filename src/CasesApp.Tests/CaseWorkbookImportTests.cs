using CasesApp.ApiService.Features.DebtCases.Import;
using ClosedXML.Excel;

namespace CasesApp.Tests;

public sealed class CaseWorkbookImportTests
{
    private static readonly string[] Headers =
    [
        "CreditorId",
        "DebtorName",
        "TaxId",
        "ExternalReferenceNumber",
        "DocumentNumber",
        "IssueDate",
        "DueDate",
        "Country",
        "City",
        "PostalCode",
        "Street",
        "BuildingNumber",
        "ApartmentNumber"
    ];

    [Test]
    public void Read_ValidWorkbook_ReturnsParsedCase()
    {
        using var workbook = CreateWorkbook();
        using var stream = Save(workbook);

        var result = new WorkbookReader().Read(stream, CancellationToken.None);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Rows, Has.Count.EqualTo(1));
        Assert.That(result.Rows[0].Errors, Is.Empty);
        Assert.That(result.Rows[0].Case?.DebtorName, Is.EqualTo("Ada Example"));
        Assert.That(result.Rows[0].Case?.TaxId, Is.EqualTo("0012345678"));
        Assert.That(result.Rows[0].Case?.IssueDate, Is.EqualTo(new DateOnly(2026, 1, 2)));
        Assert.That(result.Rows[0].Case?.DueDate, Is.EqualTo(new DateOnly(2026, 2, 2)));
    }

    [Test]
    public void Read_ExcelDateCells_ReturnsDateOnlyValues()
    {
        using var workbook = CreateWorkbook();
        var worksheet = workbook.Worksheet("Cases");
        worksheet.Cell(2, 6).Value = new DateTime(2026, 3, 4);
        worksheet.Cell(2, 6).Style.DateFormat.Format = "yyyy-mm-dd";
        worksheet.Cell(2, 7).Value = new DateTime(2026, 4, 5);
        worksheet.Cell(2, 7).Style.DateFormat.Format = "yyyy-mm-dd";
        using var stream = Save(workbook);

        var result = new WorkbookReader().Read(stream, CancellationToken.None);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Rows[0].Case?.IssueDate, Is.EqualTo(new DateOnly(2026, 3, 4)));
        Assert.That(result.Rows[0].Case?.DueDate, Is.EqualTo(new DateOnly(2026, 4, 5)));
    }

    [Test]
    public void Read_InvalidRow_ReportsErrorsWithoutRejectingOtherRows()
    {
        using var workbook = CreateWorkbook();
        var worksheet = workbook.Worksheet("Cases");
        AddValidRow(worksheet, 3);
        worksheet.Cell(3, Headers.ToList().IndexOf("TaxId") + 1).Value = 123456;
        worksheet.Cell(3, Headers.ToList().IndexOf("DueDate") + 1).Value = "2025-01-01";

        using var stream = Save(workbook);
        var result = new WorkbookReader().Read(stream, CancellationToken.None);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Rows, Has.Count.EqualTo(2));
        Assert.That(result.Rows[0].Case, Is.Not.Null);
        Assert.That(result.Rows[1].RowNumber, Is.EqualTo(3));
        Assert.That(result.Rows[1].Case, Is.Null);
        Assert.That(result.Rows[1].Errors, Has.Some.Contains("TaxId"));
        Assert.That(result.Rows[1].Errors, Has.Some.Contains("DueDate"));
    }

    [Test]
    public void Read_FormulaCell_ReportsRowValidationError()
    {
        using var workbook = CreateWorkbook();
        workbook.Worksheet("Cases").Cell(2, 2).FormulaA1 = "\"Calculated name\"";
        using var stream = Save(workbook);

        var result = new WorkbookReader().Read(stream, CancellationToken.None);

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.Rows[0].Case, Is.Null);
        Assert.That(result.Rows[0].Errors, Has.Some.Contains("formula"));
    }

    [Test]
    public void Read_MissingRequiredHeader_RejectsWorkbook()
    {
        using var workbook = CreateWorkbook();
        workbook.Worksheet("Cases").Cell(1, Headers.Length).Clear();
        using var stream = Save(workbook);

        var result = new WorkbookReader().Read(stream, CancellationToken.None);

        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Error, Does.Contain("missing"));
    }

    private static XLWorkbook CreateWorkbook()
    {
        var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Cases");
        for (var index = 0; index < Headers.Length; index++)
        {
            worksheet.Cell(1, index + 1).Value = Headers[index];
        }

        AddValidRow(worksheet, 2);
        return workbook;
    }

    private static void AddValidRow(IXLWorksheet worksheet, int row)
    {
        var values = new object[]
        {
            "d867b81b-762c-4a59-9abd-90dcc404d11b",
            "Ada Example",
            "0012345678",
            "EXT-001",
            "DOC-001",
            "2026-01-02",
            "2026-02-02",
            "PL",
            "Warsaw",
            "00-001",
            "Main Street",
            "10",
            ""
        };

        for (var index = 0; index < values.Length; index++)
        {
            worksheet.Cell(row, index + 1).Value = XLCellValue.FromObject(values[index]);
        }
    }

    private static MemoryStream Save(XLWorkbook workbook)
    {
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }
}
