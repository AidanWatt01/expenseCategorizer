namespace Expense.Api.Contracts;

public sealed record TransactionResponse(
    int Id,
    DateTime Date,
    string Description,
    decimal Amount,
    string? PredictedCategory,
    float? Confidence,
    string? FinalCategory,
    string Status);
