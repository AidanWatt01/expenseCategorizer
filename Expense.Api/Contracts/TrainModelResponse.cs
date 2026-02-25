using Expense.ML.Contracts;

namespace Expense.Api.Contracts;

public sealed record TrainModelResponse(
    int ModelVersionId,
    string Version,
    DateTime TrainedAt,
    int LabeledCount,
    int CategoryCount,
    double MicroAccuracy,
    double MacroAccuracy,
    double LogLoss,
    IReadOnlyList<ConfusionMatrixRow> ConfusionMatrix,
    string ModelFilePath);
