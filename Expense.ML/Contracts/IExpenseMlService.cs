namespace Expense.ML.Contracts;

public interface IExpenseMlService
{
    TrainingResult TrainAndSave(IReadOnlyCollection<TrainingRow> rows, string modelFilePath);

    PredictionResult Predict(string modelFilePath, PredictionInput input);

    IReadOnlyList<BatchPredictionResult> PredictBatch(string modelFilePath, IReadOnlyCollection<BatchPredictionInput> inputs);
}
