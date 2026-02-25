namespace Expense.Api.Contracts;

public sealed record ModelVersionResponse(
    int Id,
    string Version,
    DateTime TrainedAt,
    int TrainingRowCount,
    int CategoryCount,
    double MicroAccuracy,
    double MacroAccuracy,
    double LogLoss,
    bool IsActive);
