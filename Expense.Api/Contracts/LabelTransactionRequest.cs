namespace Expense.Api.Contracts;

public sealed record LabelTransactionRequest(string Category, string? ChangedBy);
