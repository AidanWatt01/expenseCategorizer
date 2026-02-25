namespace Expense.ML.Contracts;

public sealed record PredictionResult(string PredictedCategory, float Confidence, IReadOnlyList<PredictionProbability> TopProbabilities);
