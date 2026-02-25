namespace Expense.ML.Contracts;

public sealed record BatchPredictionInput(int Id, string Description, float Amount);
