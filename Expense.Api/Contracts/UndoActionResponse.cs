namespace Expense.Api.Contracts;

public sealed record UndoActionResponse(int UpdatedCount, string ActionGroupId, string UndoneActionGroupId);
