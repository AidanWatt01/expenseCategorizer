using Expense.Data;
using Microsoft.EntityFrameworkCore;

namespace Expense.Api.Endpoints;

public static class InsightsEndpoints
{
    public static IEndpointRouteBuilder MapInsightsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/insights").WithTags("Insights");

        group.MapGet("/monthly-spend-by-category", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var transactions = await db.Transactions.AsNoTracking().ToListAsync(cancellationToken);
            var data = transactions
                .GroupBy(t => new
                {
                    Month = new DateTime(t.Date.Year, t.Date.Month, 1),
                    Category = ResolveCategory(t.Category, t.PredictedCategory)
                })
                .Select(grouping => new
                {
                    month = grouping.Key.Month,
                    category = grouping.Key.Category,
                    total = grouping.Sum(x => Math.Abs((double)x.Amount))
                })
                .OrderBy(item => item.month)
                .ThenBy(item => item.category)
                .ToList();

            return Results.Ok(data);
        });

        group.MapGet("/top-merchants", async (ExpenseDbContext db, int? top, CancellationToken cancellationToken) =>
        {
            var take = Math.Clamp(top.GetValueOrDefault(10), 1, 50);

            var data = await db.Transactions
                .AsNoTracking()
                .GroupBy(t => t.Description)
                .Select(grouping => new
                {
                    merchant = grouping.Key,
                    transactionCount = grouping.Count(),
                    total = grouping.Sum(x => Math.Abs((double)x.Amount))
                })
                .OrderByDescending(item => item.total)
                .Take(take)
                .ToListAsync(cancellationToken);

            return Results.Ok(data);
        });

        group.MapGet("/unusual-spend", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var transactions = await db.Transactions.AsNoTracking().ToListAsync(cancellationToken);
            var categorized = transactions
                .Where(t => !string.IsNullOrWhiteSpace(ResolveCategory(t.Category, t.PredictedCategory)))
                .ToList();

            var byCategory = categorized
                .GroupBy(t => ResolveCategory(t.Category, t.PredictedCategory))
                .Where(grouping => grouping.Count() >= 5)
                .ToList();

            var anomalies = new List<UnusualSpendItem>();

            foreach (var grouping in byCategory)
            {
                var amounts = grouping.Select(x => Math.Abs((double)x.Amount)).ToList();
                var average = amounts.Average();
                var variance = amounts.Average(x => Math.Pow(x - average, 2));
                var standardDeviation = Math.Sqrt(variance);
                var threshold = average + (2 * standardDeviation);

                foreach (var transaction in grouping)
                {
                    var amount = Math.Abs((double)transaction.Amount);
                    if (amount <= threshold)
                    {
                        continue;
                    }

                    anomalies.Add(new UnusualSpendItem(
                        transaction.Id,
                        transaction.Date,
                        transaction.Description,
                        transaction.Amount,
                        grouping.Key,
                        threshold,
                        amount / Math.Max(1d, threshold)));
                }
            }

            var sorted = anomalies
                .Cast<UnusualSpendItem>()
                .OrderByDescending(item => item.Severity)
                .Take(50)
                .ToList();

            return Results.Ok(sorted);
        });

        group.MapGet("/model-quality", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var versions = await db.ModelVersions
                .AsNoTracking()
                .OrderBy(m => m.TrainedAt)
                .Select(m => new
                {
                    m.Id,
                    m.Version,
                    m.TrainedAt,
                    m.MicroAccuracy,
                    m.MacroAccuracy,
                    m.LogLoss,
                    m.TrainingRowCount,
                    m.CategoryCount,
                    m.IsActive
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(versions);
        });

        return app;
    }

    private static string ResolveCategory(string? category, string? predictedCategory)
    {
        if (!string.IsNullOrWhiteSpace(category))
        {
            return category;
        }

        if (!string.IsNullOrWhiteSpace(predictedCategory))
        {
            return predictedCategory;
        }

        return "Uncategorized";
    }

    private sealed record UnusualSpendItem(
        int Id,
        DateTime Date,
        string Description,
        decimal Amount,
        string Category,
        double Threshold,
        double Severity);
}
