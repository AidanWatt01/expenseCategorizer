namespace Expense.Api.Contracts;

public sealed record LatestModelMetricsResponse(
    int LabeledTransactionCount,
    int TotalTransactionCount,
    ModelVersionResponse? LatestModel);
