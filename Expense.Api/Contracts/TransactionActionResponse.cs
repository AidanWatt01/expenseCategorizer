namespace Expense.Api.Contracts;

public sealed record TransactionActionResponse(TransactionResponse Transaction, string ActionGroupId);
