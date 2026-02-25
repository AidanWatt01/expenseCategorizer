namespace Expense.Api.Contracts;

public sealed record CsvPreviewResponse(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyDictionary<string, string?>> Rows);
