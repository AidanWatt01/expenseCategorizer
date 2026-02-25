using System.Text.Json;
using Expense.ML.Contracts;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms;

namespace Expense.ML.Services;

public sealed class ExpenseMlService : IExpenseMlService
{
    private readonly MLContext _mlContext;

    public ExpenseMlService()
    {
        _mlContext = new MLContext(seed: 42);
    }

    public TrainingResult TrainAndSave(IReadOnlyCollection<TrainingRow> rows, string modelFilePath)
    {
        if (rows.Count < 5)
        {
            throw new InvalidOperationException("At least 5 labeled rows are required to train a model.");
        }

        var normalizedRows = rows
            .Where(r => !string.IsNullOrWhiteSpace(r.Description) && !string.IsNullOrWhiteSpace(r.Category))
            .Select(r => new ModelInput
            {
                Description = r.Description.Trim(),
                Amount = r.Amount,
                Category = r.Category.Trim()
            })
            .ToList();

        if (normalizedRows.Count < 5)
        {
            throw new InvalidOperationException("Not enough valid rows after normalization.");
        }

        var categories = normalizedRows
            .Select(r => r.Category)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (categories.Count < 2)
        {
            throw new InvalidOperationException("At least two categories are required to train a classifier.");
        }

        var data = _mlContext.Data.LoadFromEnumerable(normalizedRows);
        var split = _mlContext.Data.TrainTestSplit(data, testFraction: 0.2, seed: 42);

        var pipeline = _mlContext.Transforms.Conversion.MapValueToKey(
                outputColumnName: "Label",
                inputColumnName: nameof(ModelInput.Category),
                keyOrdinality: ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(_mlContext.Transforms.Text.FeaturizeText(
                outputColumnName: "DescriptionFeatures",
                inputColumnName: nameof(ModelInput.Description)))
            .Append(_mlContext.Transforms.Concatenate(
                outputColumnName: "Features",
                "DescriptionFeatures",
                nameof(ModelInput.Amount)))
            .Append(_mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy(
                labelColumnName: "Label",
                featureColumnName: "Features"))
            .Append(_mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        var holdoutModel = pipeline.Fit(split.TrainSet);
        var holdoutPredictions = holdoutModel.Transform(split.TestSet);
        var metrics = _mlContext.MulticlassClassification.Evaluate(holdoutPredictions, labelColumnName: "Label", scoreColumnName: "Score");

        var finalModel = pipeline.Fit(data);

        var modelDirectory = Path.GetDirectoryName(modelFilePath);
        if (!string.IsNullOrWhiteSpace(modelDirectory))
        {
            Directory.CreateDirectory(modelDirectory);
        }

        _mlContext.Model.Save(finalModel, data.Schema, modelFilePath);

        var metadataPath = GetMetadataPath(modelFilePath);
        var metadata = new ModelMetadata(categories);
        File.WriteAllText(metadataPath, JsonSerializer.Serialize(metadata));

        return new TrainingResult(
            metrics.MicroAccuracy,
            metrics.MacroAccuracy,
            metrics.LogLoss,
            normalizedRows.Count,
            categories.Count,
            categories,
            BuildConfusionMatrix(metrics.ConfusionMatrix, categories),
            modelFilePath,
            metadataPath);
    }

    public PredictionResult Predict(string modelFilePath, PredictionInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Description))
        {
            throw new ArgumentException("Description is required.", nameof(input));
        }

        var categories = LoadCategories(modelFilePath);
        var model = LoadModel(modelFilePath, out _);

        var engine = _mlContext.Model.CreatePredictionEngine<ModelInput, ModelOutput>(model);
        var output = engine.Predict(new ModelInput
        {
            Description = input.Description,
            Amount = input.Amount,
            Category = string.Empty
        });

        return BuildPredictionResult(output, categories);
    }

    public IReadOnlyList<BatchPredictionResult> PredictBatch(string modelFilePath, IReadOnlyCollection<BatchPredictionInput> inputs)
    {
        if (inputs.Count == 0)
        {
            return [];
        }

        var categories = LoadCategories(modelFilePath);
        var model = LoadModel(modelFilePath, out _);

        var rows = inputs
            .Select(x => new
            {
                x.Id,
                Input = new ModelInput
                {
                    Description = x.Description,
                    Amount = x.Amount,
                    Category = string.Empty
                }
            })
            .ToList();

        var data = _mlContext.Data.LoadFromEnumerable(rows.Select(r => r.Input));
        var transformed = model.Transform(data);
        var outputs = _mlContext.Data.CreateEnumerable<ModelOutput>(transformed, reuseRowObject: false).ToList();

        var results = new List<BatchPredictionResult>(outputs.Count);
        for (var i = 0; i < outputs.Count; i++)
        {
            var prediction = BuildPredictionResult(outputs[i], categories);
            results.Add(new BatchPredictionResult(rows[i].Id, prediction.PredictedCategory, prediction.Confidence));
        }

        return results;
    }

    private ITransformer LoadModel(string modelFilePath, out DataViewSchema schema)
    {
        if (!File.Exists(modelFilePath))
        {
            throw new FileNotFoundException("Model file not found.", modelFilePath);
        }

        return _mlContext.Model.Load(modelFilePath, out schema);
    }

    private static string GetMetadataPath(string modelFilePath)
    {
        return $"{modelFilePath}.meta.json";
    }

    private static IReadOnlyList<string> LoadCategories(string modelFilePath)
    {
        var metadataPath = GetMetadataPath(modelFilePath);
        if (!File.Exists(metadataPath))
        {
            throw new FileNotFoundException("Model metadata file not found.", metadataPath);
        }

        var metadata = JsonSerializer.Deserialize<ModelMetadata>(File.ReadAllText(metadataPath));
        if (metadata is null || metadata.Categories.Count == 0)
        {
            throw new InvalidOperationException("Model metadata is invalid.");
        }

        return metadata.Categories;
    }

    private static PredictionResult BuildPredictionResult(ModelOutput output, IReadOnlyList<string> categories)
    {
        var normalizedScores = ToSoftmax(output.Score);

        var probabilities = categories
            .Select((category, index) => new PredictionProbability(
                category,
                index < normalizedScores.Count ? normalizedScores[index] : 0f))
            .OrderByDescending(x => x.Probability)
            .ToList();

        var topPrediction = probabilities.First();
        var topThree = probabilities.Take(3).ToList();

        return new PredictionResult(topPrediction.Category, topPrediction.Probability, topThree);
    }

    private static IReadOnlyList<float> ToSoftmax(IReadOnlyList<float> values)
    {
        if (values.Count == 0)
        {
            return [];
        }

        var max = values.Max();
        var exp = values.Select(v => MathF.Exp(v - max)).ToArray();
        var sum = exp.Sum();

        if (sum <= 0f)
        {
            return Enumerable.Repeat(0f, values.Count).ToArray();
        }

        return exp.Select(v => v / sum).ToArray();
    }

    private static IReadOnlyList<ConfusionMatrixRow> BuildConfusionMatrix(ConfusionMatrix matrix, IReadOnlyList<string> categories)
    {
        var rows = new List<ConfusionMatrixRow>();

        for (var actualIndex = 0; actualIndex < matrix.NumberOfClasses; actualIndex++)
        {
            var actualCategory = actualIndex < categories.Count ? categories[actualIndex] : $"Class_{actualIndex}";
            var predictions = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            for (var predictedIndex = 0; predictedIndex < matrix.NumberOfClasses; predictedIndex++)
            {
                var predictedCategory = predictedIndex < categories.Count ? categories[predictedIndex] : $"Class_{predictedIndex}";
                predictions[predictedCategory] = matrix.Counts[actualIndex][predictedIndex];
            }

            rows.Add(new ConfusionMatrixRow(actualCategory, predictions));
        }

        return rows;
    }
}
