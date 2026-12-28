using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Features.PaymentImport;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace CasesApp.Tests;

public sealed class PaymentWorkbookImportTests
{
    private static readonly string[] Headers =
    [
        "CaseId",
        "ExternalId",
        "PaymentDate",
        "TotalAmount",
        "PrincipalAllocation",
        "InterestAllocation",
        "AdditionalCostsAllocation"
    ];

    [Test]
    public async Task Import_ValidWorkbook_RecordsPaymentAndUpdatesAccount()
    {
        await using var fixture = await ImportFixture.CreateAsync();
        using var workbook = CreateWorkbook();
        using var stream = Save(workbook);

        var result = await fixture.Service.ImportAsync(stream, CancellationToken.None);
        var account = await fixture.DbContext.Accounts.AsNoTracking().SingleAsync();
        var payment = await fixture.DbContext.Payments.AsNoTracking().SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Response.ImportedRows, Is.EqualTo(1));
            Assert.That(result.Response.Rows[0].Status, Is.EqualTo("Imported"));
            Assert.That(result.Response.Rows[0].PaymentId, Is.EqualTo(payment.PaymentId));
            Assert.That(account.PrincipalPaid, Is.EqualTo(60m));
            Assert.That(account.InterestPaid, Is.EqualTo(10m));
            Assert.That(payment.ExternalId, Is.EqualTo("receipt-001"));
        });
    }

    [Test]
    public async Task Import_MalformedWorkbookRejectsAndInvalidRowsRemainExplicit()
    {
        await using var fixture = await ImportFixture.CreateAsync();
        using var malformed = new MemoryStream("not an xlsx"u8.ToArray());

        var malformedResult = await fixture.Service.ImportAsync(malformed, CancellationToken.None);

        Assert.That(malformedResult.IsValidWorkbook, Is.False);
        Assert.That(malformedResult.Response.Message, Is.EqualTo(
            "The uploaded file is not a readable .xlsx workbook."));

        using var workbook = CreateWorkbook();
        var worksheet = workbook.Worksheet("Payments");
        AddValidRow(worksheet, 3, "receipt-002");
        worksheet.Cell(3, Headers.ToList().IndexOf("TotalAmount") + 1).Value = "not numeric";
        using var stream = Save(workbook);

        var result = await fixture.Service.ImportAsync(stream, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Response.TotalRows, Is.EqualTo(2));
            Assert.That(result.Response.ImportedRows, Is.EqualTo(1));
            Assert.That(result.Response.Rows[0].Status, Is.EqualTo("Imported"));
            Assert.That(result.Response.Rows[1].Status, Is.EqualTo("Failed"));
            Assert.That(result.Response.Rows[1].Errors, Has.Some.Contains("TotalAmount"));
        });
    }

    [Test]
    public async Task Import_DuplicateExternalIdImportsAtMostOnce()
    {
        await using var fixture = await ImportFixture.CreateAsync();
        using var workbook = CreateWorkbook();
        AddValidRow(workbook.Worksheet("Payments"), 3, "receipt-001");
        using var stream = Save(workbook);

        var result = await fixture.Service.ImportAsync(stream, CancellationToken.None);
        var repeatedImport = await fixture.Service.ImportAsync(stream, CancellationToken.None);
        var account = await fixture.DbContext.Accounts.AsNoTracking().SingleAsync();
        var paymentCount = await fixture.DbContext.Payments.CountAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Response.ImportedRows, Is.EqualTo(1));
            Assert.That(result.Response.DuplicateRows, Is.EqualTo(1));
            Assert.That(result.Response.Rows[1].Status, Is.EqualTo("Duplicate"));
            Assert.That(result.Response.Rows[1].PaymentId, Is.Null);
            Assert.That(repeatedImport.Response.ImportedRows, Is.Zero);
            Assert.That(repeatedImport.Response.DuplicateRows, Is.EqualTo(2));
            Assert.That(paymentCount, Is.EqualTo(1));
            Assert.That(account.PrincipalPaid, Is.EqualTo(60m));
        });
    }

    private static XLWorkbook CreateWorkbook()
    {
        var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Payments");
        for (var index = 0; index < Headers.Length; index++)
        {
            worksheet.Cell(1, index + 1).Value = Headers[index];
        }

        AddValidRow(worksheet, 2, "receipt-001");
        return workbook;
    }

    private static void AddValidRow(IXLWorksheet worksheet, int row, string externalId)
    {
        var values = new object[]
        {
            ImportFixture.CaseId.ToString(),
            externalId,
            "2026-12-01",
            70m,
            60m,
            10m,
            0m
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

    private sealed class ImportFixture : IAsyncDisposable
    {
        public static readonly Guid CaseId = Guid.Parse("d867b81b-762c-4a59-9abd-90dcc404d11b");

        private readonly SqliteConnection connection;

        private ImportFixture(SqliteConnection connection, PaymentsDbContext dbContext)
        {
            this.connection = connection;
            DbContext = dbContext;
            Service = new PaymentWorkbookImportService(
                dbContext,
                new WorkbookReader(),
                new FixedTimeProvider(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero)));
        }

        public PaymentsDbContext DbContext { get; }
        public PaymentWorkbookImportService Service { get; }

        public static async Task<ImportFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<PaymentsDbContext>()
                .UseSqlite(connection)
                .Options;
            var dbContext = new PaymentsDbContext(options);
            await dbContext.Database.EnsureCreatedAsync();
            await dbContext.Accounts.AddAsync(FinancialAccount.Create(
                CaseId,
                "PLN",
                100m,
                20m,
                10m,
                0m,
                InterestType.None,
                new DateOnly(2026, 1, 1),
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
            await dbContext.SaveChangesAsync();

            return new ImportFixture(connection, dbContext);
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
