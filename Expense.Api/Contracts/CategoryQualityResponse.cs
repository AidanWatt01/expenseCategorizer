namespace Expense.Api.Contracts;

public sealed record CategoryQualityResponse(
    string Category,
    int Support,
    int PredictedCount,
    int TruePositive,
    double Precision,
    double Recall,
    double F1Score);
