namespace Expense.Api.Contracts;

public sealed record ImportSkipReason(string Reason, int Count);

public sealed record ImportResultResponse(
    int ImportedCount,
    int SkippedCount,
    IReadOnlyList<ImportSkipReason> TopSkipReasons);
