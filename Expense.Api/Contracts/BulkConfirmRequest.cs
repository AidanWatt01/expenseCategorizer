namespace Expense.Api.Contracts;

public sealed record BulkConfirmRequest(IReadOnlyCollection<int> TransactionIds, string? ChangedBy);
