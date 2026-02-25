namespace Expense.Api.Contracts;

public sealed record BulkActionResponse(int UpdatedCount, string? ActionGroupId);
