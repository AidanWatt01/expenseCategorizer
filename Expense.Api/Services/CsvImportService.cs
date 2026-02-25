using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Expense.Api.Contracts;

namespace Expense.Api.Services;

public sealed class CsvImportService
{
    private static readonly string[] DateAliases = ["date", "transactiondate", "posteddate", "postingdate", "valuedate"];
    private static readonly string[] DescriptionAliases = ["description", "merchant", "name", "memo", "narration", "details", "reference", "originaldescription"];
    private static readonly string[] AmountAliases = ["amount", "value", "transactionamount", "total", "debit", "credit", "moneyin", "moneyout"];
    private static readonly string[] IncomingAmountAliases = ["moneyin", "credit", "deposit", "inflow", "received", "income"];
    private static readonly string[] OutgoingAmountAliases = ["moneyout", "debit", "withdrawal", "withdraw", "outflow", "spent", "payment", "fee", "charges"];

    public async Task<CsvPreviewResponse> PreviewAutoAsync(Stream csvStream, int rowCount = 20, CancellationToken cancellationToken = default)
    {
        var bytes = await ReadAllBytesAsync(csvStream, cancellationToken);
        var mode = await DetectBestModeAsync(bytes, cancellationToken);

        await using var stream = new MemoryStream(bytes, writable: false);
        return await PreviewAsync(stream, mode.HasHeader, rowCount, cancellationToken);
    }

    public async Task<AutoParseResult> ParseTransactionsAutoAsync(Stream csvStream, CancellationToken cancellationToken = default)
    {
        var bytes = await ReadAllBytesAsync(csvStream, cancellationToken);
        var mode = await DetectBestModeAsync(bytes, cancellationToken);

        await using var stream = new MemoryStream(bytes, writable: false);
        var parseResult = await ParseTransactionsAsync(
            stream,
            mode.HasHeader,
            dateColumn: null,
            descriptionColumn: null,
            amountColumn: null,
            cancellationToken);

        return new AutoParseResult(parseResult.Rows, parseResult.SkippedCount, mode.HasHeader, parseResult.SkipReasons);
    }

    public async Task<CsvPreviewResponse> PreviewAsync(Stream csvStream, bool hasHeader, int rowCount = 20, CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(csvStream, leaveOpen: true);
        var config = CreateConfig(hasHeader);
        using var csv = new CsvReader(reader, config);

        var headers = new List<string>();
        if (hasHeader)
        {
            if (await csv.ReadAsync())
            {
                csv.ReadHeader();
                headers = csv.HeaderRecord?.ToList() ?? [];
            }
        }

        var rows = new List<IReadOnlyDictionary<string, string?>>();

        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var record = csv.Parser.Record ?? [];
            if (record.Length == 0)
            {
                continue;
            }

            if (!hasHeader && headers.Count == 0)
            {
                headers = Enumerable.Range(0, record.Length).Select(index => $"Column{index}").ToList();
            }

            var row = BuildRow(headers, record);
            rows.Add(row);

            if (rows.Count >= rowCount)
            {
                break;
            }
        }

        return new CsvPreviewResponse(headers, rows);
    }

    public async Task<ParseTransactionsResult> ParseTransactionsAsync(
        Stream csvStream,
        bool hasHeader,
        string? dateColumn,
        string? descriptionColumn,
        string? amountColumn,
        CancellationToken cancellationToken = default)
    {
        using var reader = new StreamReader(csvStream, leaveOpen: true);
        var config = CreateConfig(hasHeader);
        using var csv = new CsvReader(reader, config);

        var headers = new List<string>();
        if (hasHeader)
        {
            if (await csv.ReadAsync())
            {
                csv.ReadHeader();
                headers = csv.HeaderRecord?.ToList() ?? [];
            }
        }

        var dateColumnKey = ResolveColumn(headers, dateColumn, DateAliases, defaultIndex: 0, hasHeader);
        var descriptionColumnKey = ResolveColumn(headers, descriptionColumn, DescriptionAliases, defaultIndex: 1, hasHeader);
        var amountColumnKey = ResolveColumn(headers, amountColumn, AmountAliases, defaultIndex: 2, hasHeader);

        var rows = new List<ParsedTransactionRow>();
        var skipped = 0;
        var diagnostics = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var record = csv.Parser.Record ?? [];
            if (record.Length == 0)
            {
                continue;
            }

            if (!hasHeader && headers.Count == 0)
            {
                headers = Enumerable.Range(0, record.Length).Select(index => $"Column{index}").ToList();
            }

            var row = BuildRow(headers, record);

            if (!TryGetField(row, dateColumnKey, out var rawDate))
            {
                skipped++;
                IncrementReason(diagnostics, "missing_date");
                continue;
            }

            if (!TryGetField(row, descriptionColumnKey, out var description))
            {
                skipped++;
                IncrementReason(diagnostics, "missing_description");
                continue;
            }

            var hasValidDate = TryParseDate(rawDate, out var date);
            if (!hasValidDate || string.IsNullOrWhiteSpace(description))
            {
                skipped++;
                IncrementReason(diagnostics, !hasValidDate ? "invalid_date" : "missing_description");
                continue;
            }

            if (!TryResolveAmount(row, amountColumnKey, out var amount, out var amountFailure))
            {
                skipped++;
                IncrementReason(diagnostics, amountFailure == AmountResolutionFailure.InvalidAmountValue ? "invalid_amount" : "missing_amount");
                continue;
            }

            rows.Add(new ParsedTransactionRow(date, description.Trim(), amount));
        }

        return new ParseTransactionsResult(rows, skipped, diagnostics);
    }

    private static CsvConfiguration CreateConfig(bool hasHeader)
    {
        return new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = hasHeader,
            TrimOptions = TrimOptions.Trim,
            BadDataFound = null,
            MissingFieldFound = null,
            HeaderValidated = null
        };
    }

    private static Dictionary<string, string?> BuildRow(IReadOnlyList<string> headers, IReadOnlyList<string> values)
    {
        var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < values.Count; i++)
        {
            var key = i < headers.Count ? headers[i] : $"Column{i}";
            row[key] = values[i];
        }

        return row;
    }

    private static string ResolveColumn(IReadOnlyList<string> headers, string? requested, IReadOnlyCollection<string> aliases, int defaultIndex, bool hasHeader)
    {
        if (!hasHeader)
        {
            return string.IsNullOrWhiteSpace(requested) ? $"Column{defaultIndex}" : NormalizeNoHeaderColumn(requested, defaultIndex);
        }

        if (!string.IsNullOrWhiteSpace(requested))
        {
            var exact = headers.FirstOrDefault(x => x.Equals(requested.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(exact))
            {
                return exact;
            }

            if (int.TryParse(requested.Trim(), out var requestedIndex) && requestedIndex >= 0 && requestedIndex < headers.Count)
            {
                return headers[requestedIndex];
            }
        }

        var aliasMatch = headers.FirstOrDefault(x => aliases.Contains(NormalizeHeaderKey(x), StringComparer.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(aliasMatch))
        {
            return aliasMatch;
        }

        if (defaultIndex >= 0 && defaultIndex < headers.Count)
        {
            return headers[defaultIndex];
        }

        throw new InvalidOperationException("Unable to resolve required CSV column mapping.");
    }

    private static string NormalizeNoHeaderColumn(string requested, int defaultIndex)
    {
        if (requested.StartsWith("Column", StringComparison.OrdinalIgnoreCase))
        {
            return requested;
        }

        return int.TryParse(requested, out var index)
            ? $"Column{index}"
            : $"Column{defaultIndex}";
    }

    private static bool TryGetField(IReadOnlyDictionary<string, string?> row, string key, out string value)
    {
        value = string.Empty;
        if (!row.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        value = raw;
        return true;
    }

    private static bool TryParseDate(string value, out DateTime date)
    {
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out date))
        {
            return true;
        }

        return DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out date);
    }

    private static bool TryParseAmount(string value, out decimal amount)
    {
        if (decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.InvariantCulture, out amount))
        {
            return true;
        }

        return decimal.TryParse(value, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.CurrentCulture, out amount);
    }

    private static bool TryResolveAmount(
        IReadOnlyDictionary<string, string?> row,
        string amountColumnKey,
        out decimal amount,
        out AmountResolutionFailure failure)
    {
        var encounteredAmountField = false;
        var encounteredInvalidAmount = false;

        if (TryGetField(row, amountColumnKey, out var directRawAmount))
        {
            encounteredAmountField = true;
            if (TryParseAmount(directRawAmount, out var directAmount))
            {
                amount = NormalizeAmountSign(amountColumnKey, directAmount);
                failure = AmountResolutionFailure.None;
                return true;
            }

            encounteredInvalidAmount = true;
        }

        if (TryParseSplitAmount(row, out amount))
        {
            failure = AmountResolutionFailure.None;
            return true;
        }

        foreach (var field in row)
        {
            var normalizedKey = NormalizeHeaderKey(field.Key);
            if (!AmountAliases.Contains(normalizedKey, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            encounteredAmountField = true;
            if (string.IsNullOrWhiteSpace(field.Value))
            {
                continue;
            }

            if (!TryParseAmount(field.Value, out var fallbackAmount))
            {
                encounteredInvalidAmount = true;
                continue;
            }

            amount = NormalizeAmountSign(field.Key, fallbackAmount);
            failure = AmountResolutionFailure.None;
            return true;
        }

        amount = 0m;
        failure = encounteredInvalidAmount
            ? AmountResolutionFailure.InvalidAmountValue
            : encounteredAmountField
                ? AmountResolutionFailure.MissingAmountField
                : AmountResolutionFailure.MissingAmountField;
        return false;
    }

    private static bool TryParseSplitAmount(IReadOnlyDictionary<string, string?> row, out decimal amount)
    {
        var hasMoneyIn = TryGetFieldByAliases(row, IncomingAmountAliases, out var rawMoneyIn);
        var hasMoneyOut = TryGetFieldByAliases(row, OutgoingAmountAliases, out var rawMoneyOut);

        decimal moneyIn = 0m;
        decimal moneyOut = 0m;
        var parsedInOk = hasMoneyIn && TryParseAmount(rawMoneyIn, out moneyIn);
        var parsedOutOk = hasMoneyOut && TryParseAmount(rawMoneyOut, out moneyOut);
        var parsedMoneyIn = parsedInOk ? moneyIn : 0m;
        var parsedMoneyOut = parsedOutOk ? moneyOut : 0m;

        if (!parsedInOk && !parsedOutOk)
        {
            amount = 0m;
            return false;
        }

        var normalizedOut = parsedMoneyOut < 0m ? Math.Abs(parsedMoneyOut) : parsedMoneyOut;
        amount = parsedMoneyIn - normalizedOut;
        return true;
    }

    private static bool TryGetFieldByAliases(IReadOnlyDictionary<string, string?> row, IReadOnlyCollection<string> aliases, out string value)
    {
        foreach (var field in row)
        {
            if (!aliases.Contains(NormalizeHeaderKey(field.Key), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(field.Value))
            {
                continue;
            }

            value = field.Value;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static decimal NormalizeAmountSign(string headerKey, decimal amount)
    {
        var normalized = NormalizeHeaderKey(headerKey);
        if (OutgoingAmountAliases.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return amount > 0m ? -amount : amount;
        }

        if (IncomingAmountAliases.Contains(normalized, StringComparer.OrdinalIgnoreCase))
        {
            return amount < 0m ? Math.Abs(amount) : amount;
        }

        return amount;
    }

    private static string NormalizeHeaderKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Concat(value.Where(char.IsLetterOrDigit)).ToLowerInvariant();
    }

    private async Task<DetectedMode> DetectBestModeAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        var withHeader = await EvaluateModeAsync(bytes, hasHeader: true, cancellationToken);
        var withoutHeader = await EvaluateModeAsync(bytes, hasHeader: false, cancellationToken);

        if (withHeader.RowsCount > withoutHeader.RowsCount)
        {
            return new DetectedMode(true);
        }

        if (withoutHeader.RowsCount > withHeader.RowsCount)
        {
            return new DetectedMode(false);
        }

        if (withHeader.SkippedCount <= withoutHeader.SkippedCount)
        {
            return new DetectedMode(true);
        }

        return new DetectedMode(false);
    }

    private async Task<ModeEvaluation> EvaluateModeAsync(byte[] bytes, bool hasHeader, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(bytes, writable: false);
        var result = await ParseTransactionsAsync(
            stream,
            hasHeader,
            dateColumn: null,
            descriptionColumn: null,
            amountColumn: null,
            cancellationToken);

        return new ModeEvaluation(result.Rows.Count, result.SkippedCount);
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream is MemoryStream memoryStream && memoryStream.TryGetBuffer(out var buffer))
        {
            return buffer.Array is null
                ? memoryStream.ToArray()
                : buffer.Array.AsSpan(buffer.Offset, buffer.Count).ToArray();
        }

        await using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }

    private sealed record ModeEvaluation(int RowsCount, int SkippedCount);

    private sealed record DetectedMode(bool HasHeader);

    private static void IncrementReason(IDictionary<string, int> diagnostics, string reason)
    {
        diagnostics[reason] = diagnostics.TryGetValue(reason, out var count) ? count + 1 : 1;
    }

    private enum AmountResolutionFailure
    {
        None = 0,
        MissingAmountField = 1,
        InvalidAmountValue = 2
    }
}

public sealed record ParsedTransactionRow(DateTime Date, string Description, decimal Amount);

public sealed record ParseTransactionsResult(
    IReadOnlyList<ParsedTransactionRow> Rows,
    int SkippedCount,
    IReadOnlyDictionary<string, int> SkipReasons);

public sealed record AutoParseResult(
    IReadOnlyList<ParsedTransactionRow> Rows,
    int SkippedCount,
    bool HasHeaderDetected,
    IReadOnlyDictionary<string, int> SkipReasons);
