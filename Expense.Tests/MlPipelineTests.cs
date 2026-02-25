using Expense.ML.Contracts;
using Expense.ML.Services;

namespace Expense.Tests;

public sealed class MlPipelineTests
{
    [Fact]
    public void TrainAndSave_ReturnsMetricsAndArtifacts()
    {
        var service = new ExpenseMlService();
        var rows = GetTrainingRows();

        var tempDirectory = Path.Combine(Path.GetTempPath(), "expense-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        var modelPath = Path.Combine(tempDirectory, "model.zip");
        var result = service.TrainAndSave(rows, modelPath);

        Assert.True(File.Exists(modelPath));
        Assert.True(File.Exists($"{modelPath}.meta.json"));
        Assert.InRange(result.MicroAccuracy, 0d, 1d);
        Assert.InRange(result.MacroAccuracy, 0d, 1d);
        Assert.True(result.LogLoss >= 0d);
        Assert.True(result.CategoryCount >= 2);
        Assert.NotEmpty(result.ConfusionMatrix);

        var prediction = service.Predict(modelPath, new PredictionInput("Dinner restaurant", 18.50f));
        Assert.False(string.IsNullOrWhiteSpace(prediction.PredictedCategory));
        Assert.InRange(prediction.Confidence, 0f, 1f);
        Assert.NotEmpty(prediction.TopProbabilities);
    }

    [Fact]
    public void TrainAndSave_IsStableForFixedInputDataset()
    {
        var service = new ExpenseMlService();
        var rows = GetTrainingRows();

        var tempDirectory = Path.Combine(Path.GetTempPath(), "expense-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        var modelPathA = Path.Combine(tempDirectory, "model-a.zip");
        var modelPathB = Path.Combine(tempDirectory, "model-b.zip");

        var resultA = service.TrainAndSave(rows, modelPathA);
        var resultB = service.TrainAndSave(rows, modelPathB);

        Assert.True(Math.Abs(resultA.MicroAccuracy - resultB.MicroAccuracy) < 0.15);
        Assert.True(Math.Abs(resultA.MacroAccuracy - resultB.MacroAccuracy) < 0.15);
        Assert.True(Math.Abs(resultA.LogLoss - resultB.LogLoss) < 0.8);

        var probe = new PredictionInput("Trader Joe's grocery run", 52.3f);
        var predictionA = service.Predict(modelPathA, probe);
        var predictionB = service.Predict(modelPathB, probe);

        Assert.Equal(predictionA.PredictedCategory, predictionB.PredictedCategory);
        Assert.True(Math.Abs(predictionA.Confidence - predictionB.Confidence) < 0.2f);
    }

    [Fact]
    public void Predict_ReturnsOrderedTopProbabilities_WithBoundedValues()
    {
        var service = new ExpenseMlService();
        var rows = GetTrainingRows();

        var tempDirectory = Path.Combine(Path.GetTempPath(), "expense-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        var modelPath = Path.Combine(tempDirectory, "model.zip");
        service.TrainAndSave(rows, modelPath);

        var prediction = service.Predict(modelPath, new PredictionInput("Monthly electric bill", 118.0f));

        Assert.NotEmpty(prediction.TopProbabilities);

        var probabilities = prediction.TopProbabilities.Select(x => x.Probability).ToList();
        Assert.All(probabilities, value => Assert.InRange(value, 0f, 1f));
        Assert.True(probabilities.SequenceEqual(probabilities.OrderByDescending(x => x)));
    }

    private static List<TrainingRow> GetTrainingRows()
    {
        return
        [
            new("Whole Foods Market", 85.22f, "Groceries"),
            new("Trader Joe's", 41.10f, "Groceries"),
            new("Kroger Store", 62.88f, "Groceries"),
            new("Chipotle", 13.75f, "Dining"),
            new("Local Cafe", 9.20f, "Dining"),
            new("Pizza Place", 21.00f, "Dining"),
            new("Apartment Rent", 1450.00f, "Housing"),
            new("Landlord Payment", 1450.00f, "Housing"),
            new("Monthly Lease", 1450.00f, "Housing"),
            new("Electric Utility", 120.00f, "Utilities"),
            new("Water Utility", 45.00f, "Utilities"),
            new("Gas Utility", 70.00f, "Utilities")
        ];
    }
}
