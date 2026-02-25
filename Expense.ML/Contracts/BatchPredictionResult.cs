namespace Expense.ML.Contracts;

public sealed record BatchPredictionResult(int Id, string PredictedCategory, float Confidence);
