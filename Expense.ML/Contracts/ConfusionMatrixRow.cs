namespace Expense.ML.Contracts;

public sealed record ConfusionMatrixRow(string ActualCategory, IReadOnlyDictionary<string, double> Predictions);
