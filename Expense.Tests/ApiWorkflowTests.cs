using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Expense.Tests;

public sealed class ApiWorkflowTests
{
    [Fact]
    public async Task FullWorkflow_ImportLabelTrainPredict_Completes()
    {
        using var factory = new ExpenseApiFactory();
        using var client = factory.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(10);

        var csv = string.Join('\n',
        [
            "Date,Description,Amount",
            "2026-01-01,Whole Foods,-85.22",
            "2026-01-02,Trader Joes,-41.10",
            "2026-01-03,Kroger,-62.88",
            "2026-01-04,Chipotle,-13.75",
            "2026-01-05,Local Cafe,-9.20",
            "2026-01-06,Pizza Place,-21.00",
            "2026-01-07,Neighborhood Market,-22.00",
            "2026-01-08,Sandwich Shop,-12.00"
        ]);

        using (var upload = new MultipartFormDataContent())
        {
            upload.Add(new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(csv))), "file", "sample.csv");
            using var importResponse = await client.PostAsync("/api/import/csv", upload);
            importResponse.EnsureSuccessStatusCode();

            var importResult = await importResponse.Content.ReadFromJsonAsync<ImportResultContract>();
            Assert.NotNull(importResult);
            Assert.Equal(8, importResult.ImportedCount);
        }

        var initialTransactions = await client.GetFromJsonAsync<TransactionsEnvelope>("/api/transactions?page=1&pageSize=100");
        Assert.NotNull(initialTransactions);
        Assert.True(initialTransactions!.Items.Count >= 8);

        var rowsToLabel = initialTransactions.Items.Take(6).ToList();
        for (var i = 0; i < rowsToLabel.Count; i++)
        {
            var category = i % 2 == 0 ? "Groceries" : "Dining";
            using var labelResponse = await client.PostAsJsonAsync(
                $"/api/transactions/{rowsToLabel[i].Id}/label",
                new { category, changedBy = "integration-test" });

            labelResponse.EnsureSuccessStatusCode();
        }

        using (var trainResponse = await client.PostAsync("/api/model/train", null))
        {
            trainResponse.EnsureSuccessStatusCode();
            var trainingResult = await trainResponse.Content.ReadFromJsonAsync<TrainModelContract>();
            Assert.NotNull(trainingResult);
            Assert.True(trainingResult!.LabeledCount >= 6);
            Assert.True(trainingResult.CategoryCount >= 2);
        }

        using (var predictResponse = await client.PostAsync("/api/transactions/predict-missing", null))
        {
            predictResponse.EnsureSuccessStatusCode();
            var predictResult = await predictResponse.Content.ReadFromJsonAsync<PredictMissingContract>();
            Assert.NotNull(predictResult);
            Assert.True(predictResult!.PredictedCount >= 1);
        }

        var afterPrediction = await client.GetFromJsonAsync<TransactionsEnvelope>("/api/transactions?page=1&pageSize=100");
        Assert.NotNull(afterPrediction);
        Assert.Contains(afterPrediction!.Items, t =>
            string.IsNullOrWhiteSpace(t.FinalCategory) &&
            !string.IsNullOrWhiteSpace(t.PredictedCategory));
    }

    private sealed record ImportResultContract(int ImportedCount, int SkippedCount);

    private sealed record PredictMissingContract(int PredictedCount);

    private sealed record TrainModelContract(int LabeledCount, int CategoryCount);

    private sealed record TransactionContract(int Id, string? PredictedCategory, string? FinalCategory, string Status);

    private sealed record TransactionsEnvelope(int TotalCount, int Page, int PageSize, IReadOnlyList<TransactionContract> Items);
}

internal sealed class ExpenseApiFactory : WebApplicationFactory<Program>
{
    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "expense-api-tests", Guid.NewGuid().ToString("N"));

    public ExpenseApiFactory()
    {
        Directory.CreateDirectory(_testDirectory);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var connectionString = $"Data Source={Path.Combine(_testDirectory, "expense-test.db")}";
            configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing || !Directory.Exists(_testDirectory))
        {
            return;
        }

        try
        {
            Directory.Delete(_testDirectory, recursive: true);
        }
        catch
        {
            // Ignore cleanup failures in tests.
        }
    }
}
