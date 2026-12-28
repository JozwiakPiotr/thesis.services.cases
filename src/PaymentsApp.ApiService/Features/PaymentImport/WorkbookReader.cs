using System.Globalization;
using System.IO.Compression;
using System.Xml;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;

namespace PaymentsApp.ApiService.Features.PaymentImport;

internal sealed class WorkbookReader
{
    private static readonly string[] ExpectedHeaders =
    [
        "CaseId",
        "ExternalId",
        "PaymentDate",
        "TotalAmount",
        "PrincipalAllocation",
        "InterestAllocation",
        "AdditionalCostsAllocation"
    ];

    private const int MaximumRows = 500;
    private const int MaximumArchiveEntries = 100;
    private const long MaximumExpandedEntryBytes = 10 * 1024 * 1024;
    private const long MaximumExpandedWorkbookBytes = 20 * 1024 * 1024;

    public WorkbookReadResult Read(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            ValidateArchive(stream, cancellationToken);
            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            if (workbook.Worksheets.Count != 1
                || !workbook.Worksheets.TryGetWorksheet("Payments", out var worksheet))
            {
                return WorkbookReadResult.Invalid(
                    "The workbook must contain only one worksheet named 'Payments'.");
            }

            var lastColumn = worksheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0;
            var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var column = 1; column <= lastColumn; column++)
            {
                var headerCell = worksheet.Row(1).Cell(column);
                var header = headerCell.GetString().Trim();
                if (headerCell.HasFormula
                    || header.Length == 0
                    || !ExpectedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase)
                    || !headers.TryAdd(header, column))
                {
                    return WorkbookReadResult.Invalid(
                        "The Payments worksheet must contain each documented column header exactly once and no extra columns.");
                }
            }

            if (ExpectedHeaders.Any(header => !headers.ContainsKey(header)))
            {
                return WorkbookReadResult.Invalid(
                    "The Payments worksheet is missing one or more required column headers.");
            }

            var lastRow = worksheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0;
            if (lastRow < 2)
            {
                return WorkbookReadResult.Invalid("The Payments worksheet contains no payment rows.");
            }

            if (lastRow - 1 > MaximumRows)
            {
                return WorkbookReadResult.Invalid($"A workbook can contain at most {MaximumRows} payment rows.");
            }

            var rows = new List<ParsedPaymentRow>();
            for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = worksheet.Row(rowNumber);
                if (Enumerable.Range(1, lastColumn).All(column => row.Cell(column).IsEmpty()))
                {
                    continue;
                }

                rows.Add(ParseRow(row, rowNumber, headers));
            }

            return rows.Count == 0
                ? WorkbookReadResult.Invalid("The Payments worksheet contains no payment rows.")
                : WorkbookReadResult.Valid(rows);
        }
        catch (InvalidWorkbookException exception)
        {
            return WorkbookReadResult.Invalid(exception.Message);
        }
        catch (Exception exception) when (IsWorkbookDataException(exception))
        {
            return WorkbookReadResult.Invalid("The uploaded file is not a readable .xlsx workbook.");
        }
    }

    private static void ValidateArchive(Stream stream, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            throw new InvalidWorkbookException("The workbook could not be processed.");
        }

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count is 0 or > MaximumArchiveEntries)
        {
            throw new InvalidWorkbookException("The workbook contains an unsupported number of files.");
        }

        long expandedBytes = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.FullName.StartsWith("/", StringComparison.Ordinal)
                || entry.FullName.Contains('\\')
                || entry.FullName.Split('/').Any(part => part is "." or "..")
                || !names.Add(entry.FullName)
                || entry.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)
                || entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidWorkbookException("The workbook contains an unsupported file entry.");
            }

            using var entryStream = entry.Open();
            var buffer = new byte[8192];
            long entryBytes = 0;
            int bytesRead;
            while ((bytesRead = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                entryBytes += bytesRead;
                expandedBytes += bytesRead;
                if (entryBytes > MaximumExpandedEntryBytes
                    || expandedBytes > MaximumExpandedWorkbookBytes)
                {
                    throw new InvalidWorkbookException("The expanded workbook exceeds the allowed size.");
                }
            }
        }
    }

    private static bool IsWorkbookDataException(Exception exception) =>
        exception is InvalidDataException
            or IOException
            or ArgumentException
            or FormatException
            or OverflowException
            or NotSupportedException
            or InvalidOperationException
            or XmlException
            or OpenXmlPackageException;

    private static ParsedPaymentRow ParseRow(
        IXLRow row,
        int rowNumber,
        IReadOnlyDictionary<string, int> headers)
    {
        var errors = new List<string>();
        var caseIdText = ReadText(row, headers, "CaseId", errors);
        var externalId = ReadText(row, headers, "ExternalId", errors);
        var caseId = Guid.Empty;
        if (caseIdText.Length > 0 && !Guid.TryParse(caseIdText, out caseId))
        {
            errors.Add("CaseId must be a valid GUID.");
        }

        if (externalId.Length > 128)
        {
            errors.Add("ExternalId cannot exceed 128 characters.");
        }
        if (externalId.Any(char.IsControl))
        {
            errors.Add("ExternalId cannot contain control characters.");
        }

        var paymentDate = ReadPaymentDate(row, headers, errors);
        var totalAmount = ReadAmount(row, headers, "TotalAmount", errors, mustBePositive: true);
        var principalAllocation = ReadAmount(row, headers, "PrincipalAllocation", errors);
        var interestAllocation = ReadAmount(row, headers, "InterestAllocation", errors);
        var additionalCostsAllocation = ReadAmount(row, headers, "AdditionalCostsAllocation", errors);

        if (totalAmount is not null
            && principalAllocation is not null
            && interestAllocation is not null
            && additionalCostsAllocation is not null
            && principalAllocation + interestAllocation + additionalCostsAllocation != totalAmount)
        {
            errors.Add("Payment allocations must sum to TotalAmount.");
        }

        var payment = errors.Count == 0
            ? new WorkbookPayment(
                caseId,
                externalId,
                paymentDate!.Value,
                totalAmount!.Value,
                principalAllocation!.Value,
                interestAllocation!.Value,
                additionalCostsAllocation!.Value)
            : null;

        return new ParsedPaymentRow(rowNumber, payment, errors);
    }

    private static string ReadText(
        IXLRow row,
        IReadOnlyDictionary<string, int> headers,
        string header,
        ICollection<string> errors)
    {
        var cell = row.Cell(headers[header]);
        if (cell.HasFormula)
        {
            errors.Add($"{header} must be a literal value, not a formula.");
            return string.Empty;
        }

        if (!cell.IsEmpty() && cell.DataType != XLDataType.Text)
        {
            errors.Add($"{header} must be stored as text.");
            return string.Empty;
        }

        var value = cell.GetString().Trim();
        if (value.Length == 0)
        {
            errors.Add($"{header} is required.");
        }

        return value;
    }

    private static DateTimeOffset? ReadPaymentDate(
        IXLRow row,
        IReadOnlyDictionary<string, int> headers,
        ICollection<string> errors)
    {
        const string header = "PaymentDate";
        var cell = row.Cell(headers[header]);
        if (cell.HasFormula)
        {
            errors.Add($"{header} must be a literal value, not a formula.");
            return null;
        }

        if (cell.DataType == XLDataType.DateTime
            && cell.TryGetValue<DateTime>(out var dateTime))
        {
            return new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
        }

        if (cell.DataType == XLDataType.Text)
        {
            var value = cell.GetString().Trim();
            if (DateTimeOffset.TryParseExact(
                    value,
                    [
                        "yyyy-MM-dd",
                        "yyyy-MM-dd'T'HH:mm:sszzz",
                        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
                        "yyyy-MM-dd'T'HH:mm:ss'Z'",
                        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"
                    ],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var paymentDate))
            {
                return paymentDate;
            }
        }

        errors.Add($"{header} must be an Excel date or ISO 8601 date/time text.");
        return null;
    }

    private static decimal? ReadAmount(
        IXLRow row,
        IReadOnlyDictionary<string, int> headers,
        string header,
        ICollection<string> errors,
        bool mustBePositive = false)
    {
        var cell = row.Cell(headers[header]);
        if (cell.HasFormula)
        {
            errors.Add($"{header} must be a literal value, not a formula.");
            return null;
        }

        if (cell.DataType != XLDataType.Number
            || !cell.TryGetValue<decimal>(out var amount))
        {
            errors.Add($"{header} must be a numeric cell.");
            return null;
        }

        if (amount < 0 || (mustBePositive && amount == 0))
        {
            errors.Add(mustBePositive
                ? $"{header} must be greater than zero."
                : $"{header} cannot be negative.");
        }
        if (decimal.Round(amount, 2) != amount)
        {
            errors.Add($"{header} cannot have more than two decimal places.");
        }
        if (amount > 9999999999999999.99m)
        {
            errors.Add($"{header} exceeds the maximum supported amount.");
        }

        return amount;
    }

    private sealed class InvalidWorkbookException(string message) : Exception(message)
    {
    }
}

internal sealed record WorkbookPayment(
    Guid CaseId,
    string ExternalId,
    DateTimeOffset PaymentDate,
    decimal TotalAmount,
    decimal PrincipalAllocation,
    decimal InterestAllocation,
    decimal AdditionalCostsAllocation);

internal sealed record ParsedPaymentRow(
    int RowNumber,
    WorkbookPayment? Payment,
    IReadOnlyList<string> Errors);

internal sealed record WorkbookReadResult(
    bool IsValid,
    IReadOnlyList<ParsedPaymentRow> Rows,
    string? Error)
{
    public static WorkbookReadResult Invalid(string error) =>
        new(false, [], error);

    public static WorkbookReadResult Valid(IReadOnlyList<ParsedPaymentRow> rows) =>
        new(true, rows, null);
}
