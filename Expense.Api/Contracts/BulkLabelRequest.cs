namespace Expense.Api.Contracts;

public sealed record BulkLabelRequest(IReadOnlyCollection<int> TransactionIds, string Category, string? ChangedBy);
