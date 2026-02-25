namespace Expense.ML.Contracts;

public sealed record TrainingResult(
    double MicroAccuracy,
    double MacroAccuracy,
    double LogLoss,
    int TrainingRowCount,
    int CategoryCount,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ConfusionMatrixRow> ConfusionMatrix,
    string ModelFilePath,
    string MetadataFilePath);
