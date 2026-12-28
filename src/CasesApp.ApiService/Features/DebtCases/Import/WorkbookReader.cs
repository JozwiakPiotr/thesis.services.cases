using System.Globalization;
using System.IO.Compression;
using ClosedXML.Excel;

namespace CasesApp.ApiService.Features.DebtCases.Import;

internal sealed class WorkbookReader
{
    private static readonly string[] ExpectedHeaders =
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
            if (!workbook.Worksheets.TryGetWorksheet("Cases", out var worksheet))
            {
                return WorkbookReadResult.Invalid("The workbook must contain a worksheet named 'Cases'.");
            }

            var headerRow = worksheet.Row(1);
            var lastColumn = worksheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0;
            var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var column = 1; column <= lastColumn; column++)
            {
                var headerCell = headerRow.Cell(column);
                var header = headerCell.GetString().Trim();
                if (headerCell.HasFormula
                    || header.Length == 0
                    || !ExpectedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase)
                    || !headers.TryAdd(header, column))
                {
                    return WorkbookReadResult.Invalid(
                        "The Cases worksheet must contain each documented column header exactly once and no extra columns.");
                }
            }

            if (ExpectedHeaders.Any(header => !headers.ContainsKey(header)))
            {
                return WorkbookReadResult.Invalid(
                    "The Cases worksheet is missing one or more required column headers.");
            }

            var lastRow = worksheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0;
            if (lastRow < 2)
            {
                return WorkbookReadResult.Invalid("The Cases worksheet contains no case rows.");
            }

            if (lastRow - 1 > MaximumRows)
            {
                return WorkbookReadResult.Invalid($"A workbook can contain at most {MaximumRows} case rows.");
            }

            var rows = new List<ParsedCaseRow>();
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

            if (rows.Count == 0)
            {
                return WorkbookReadResult.Invalid("The Cases worksheet contains no case rows.");
            }

            return WorkbookReadResult.Valid(rows);
        }
        catch (InvalidDataException exception)
        {
            return WorkbookReadResult.Invalid(exception.Message);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return WorkbookReadResult.Invalid(
                "The uploaded file is not a readable .xlsx workbook.");
        }
    }

    private static void ValidateArchive(Stream stream, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            throw new InvalidDataException("The workbook could not be processed.");
        }

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count is 0 or > MaximumArchiveEntries)
        {
            throw new InvalidDataException("The workbook contains an unsupported number of files.");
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
                throw new InvalidDataException("The workbook contains an unsupported file entry.");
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
                    throw new InvalidDataException("The expanded workbook exceeds the allowed size.");
                }
            }
        }
    }

    private static ParsedCaseRow ParseRow(
        IXLRow row,
        int rowNumber,
        IReadOnlyDictionary<string, int> headers)
    {
        var errors = new List<string>();
        var creditorIdText = ReadText(row, headers, "CreditorId", errors);
        var debtorName = ReadText(row, headers, "DebtorName", errors);
        var taxId = ReadText(row, headers, "TaxId", errors);
        var externalReferenceNumber = ReadText(row, headers, "ExternalReferenceNumber", errors);
        var documentNumber = ReadText(row, headers, "DocumentNumber", errors);
        var country = ReadText(row, headers, "Country", errors);
        var city = ReadText(row, headers, "City", errors);
        var postalCode = ReadText(row, headers, "PostalCode", errors);
        var street = ReadText(row, headers, "Street", errors, required: false);
        var buildingNumber = ReadText(row, headers, "BuildingNumber", errors);
        var apartmentNumber = ReadText(row, headers, "ApartmentNumber", errors, required: false);

        var creditorId = Guid.Empty;
        if (creditorIdText.Length > 0 && !Guid.TryParse(creditorIdText, out creditorId))
        {
            errors.Add("CreditorId must be a valid GUID.");
        }

        var issueDate = ReadDate(row, headers, "IssueDate", errors);
        var dueDate = ReadDate(row, headers, "DueDate", errors);
        ValidateLength(debtorName, 200, "DebtorName", errors);
        ValidateLength(taxId, 50, "TaxId", errors);
        ValidateLength(externalReferenceNumber, 200, "ExternalReferenceNumber", errors);
        ValidateLength(documentNumber, 200, "DocumentNumber", errors);
        ValidateLength(country, 2, "Country", errors);
        ValidateLength(city, 200, "City", errors);
        ValidateLength(postalCode, 30, "PostalCode", errors);
        ValidateLength(street, 200, "Street", errors);
        ValidateLength(buildingNumber, 50, "BuildingNumber", errors);
        ValidateLength(apartmentNumber, 50, "ApartmentNumber", errors);

        if (country.Length != 0
            && (country.Length != 2 || !country.All(char.IsAsciiLetter)))
        {
            errors.Add("Country must be a two-letter country code.");
        }

        if (issueDate is not null && dueDate is not null && dueDate < issueDate)
        {
            errors.Add("DueDate must be on or after IssueDate.");
        }

        var rowData = errors.Count == 0
            ? new WorkbookCase(
                creditorId,
                debtorName,
                taxId,
                externalReferenceNumber,
                documentNumber,
                issueDate!.Value,
                dueDate!.Value,
                country,
                city,
                postalCode,
                street,
                buildingNumber,
                apartmentNumber)
            : null;

        return new ParsedCaseRow(rowNumber, rowData, errors);
    }

    private static string ReadText(
        IXLRow row,
        IReadOnlyDictionary<string, int> headers,
        string header,
        ICollection<string> errors,
        bool required = true)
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
        if (required && value.Length == 0)
        {
            errors.Add($"{header} is required.");
        }

        return value;
    }

    private static DateOnly? ReadDate(
        IXLRow row,
        IReadOnlyDictionary<string, int> headers,
        string header,
        ICollection<string> errors)
    {
        var cell = row.Cell(headers[header]);
        if (cell.HasFormula)
        {
            errors.Add($"{header} must be a literal value, not a formula.");
            return null;
        }

        if (cell.IsEmpty())
        {
            errors.Add($"{header} is required.");
            return null;
        }

        if (cell.DataType == XLDataType.DateTime
            && cell.TryGetValue<DateTime>(out var dateTime))
        {
            return DateOnly.FromDateTime(dateTime);
        }

        if (cell.DataType == XLDataType.Text
            && DateOnly.TryParseExact(
                cell.GetString().Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            return date;
        }

        errors.Add($"{header} must be an Excel date or text in yyyy-MM-dd format.");
        return null;
    }

    private static void ValidateLength(
        string value,
        int maximumLength,
        string field,
        ICollection<string> errors)
    {
        if (value.Length > maximumLength)
        {
            errors.Add($"{field} cannot exceed {maximumLength} characters.");
        }
    }
}

internal sealed record WorkbookCase(
    Guid CreditorId,
    string DebtorName,
    string TaxId,
    string ExternalReferenceNumber,
    string DocumentNumber,
    DateOnly IssueDate,
    DateOnly DueDate,
    string Country,
    string City,
    string PostalCode,
    string Street,
    string BuildingNumber,
    string ApartmentNumber);

internal sealed record ParsedCaseRow(
    int RowNumber,
    WorkbookCase? Case,
    IReadOnlyList<string> Errors);

internal sealed record WorkbookReadResult(
    bool IsValid,
    IReadOnlyList<ParsedCaseRow> Rows,
    string? Error)
{
    public static WorkbookReadResult Invalid(string error) =>
        new(false, [], error);

    public static WorkbookReadResult Valid(IReadOnlyList<ParsedCaseRow> rows) =>
        new(true, rows, null);
}
