using Expense.Api.Contracts;
using Expense.Data;
using Microsoft.EntityFrameworkCore;

namespace Expense.Api.Endpoints;

public static class MetricsEndpoints
{
    public static IEndpointRouteBuilder MapMetricsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/metrics").WithTags("Metrics");

        group.MapGet("/model", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var labeledCount = await db.Transactions.CountAsync(t => t.Category != null && t.Category != string.Empty, cancellationToken);
            var totalCount = await db.Transactions.CountAsync(cancellationToken);

            var latest = await db.ModelVersions
                .AsNoTracking()
                .OrderByDescending(m => m.TrainedAt)
                .Select(m => new ModelVersionResponse(
                    m.Id,
                    m.Version,
                    m.TrainedAt,
                    m.TrainingRowCount,
                    m.CategoryCount,
                    m.MicroAccuracy,
                    m.MacroAccuracy,
                    m.LogLoss,
                    m.IsActive))
                .FirstOrDefaultAsync(cancellationToken);

            return Results.Ok(new LatestModelMetricsResponse(labeledCount, totalCount, latest));
        })
        .Produces<LatestModelMetricsResponse>();

        group.MapGet("/model/category-quality", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var evaluatedRows = await db.Transactions
                .AsNoTracking()
                .Where(t =>
                    t.Category != null &&
                    t.Category != string.Empty &&
                    t.PredictedCategory != null &&
                    t.PredictedCategory != string.Empty)
                .Select(t => new
                {
                    Actual = t.Category!,
                    Predicted = t.PredictedCategory!
                })
                .ToListAsync(cancellationToken);

            var categories = evaluatedRows
                .SelectMany(x => new[] { x.Actual, x.Predicted })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var metrics = categories
                .Select(category =>
                {
                    var support = evaluatedRows.Count(x => string.Equals(x.Actual, category, StringComparison.OrdinalIgnoreCase));
                    var predictedCount = evaluatedRows.Count(x => string.Equals(x.Predicted, category, StringComparison.OrdinalIgnoreCase));
                    var truePositive = evaluatedRows.Count(x =>
                        string.Equals(x.Actual, category, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(x.Predicted, category, StringComparison.OrdinalIgnoreCase));

                    var precision = predictedCount == 0 ? 0d : (double)truePositive / predictedCount;
                    var recall = support == 0 ? 0d : (double)truePositive / support;
                    var f1 = (precision + recall) <= 0d ? 0d : (2d * precision * recall) / (precision + recall);

                    return new CategoryQualityResponse(
                        category,
                        support,
                        predictedCount,
                        truePositive,
                        precision,
                        recall,
                        f1);
                })
                .OrderByDescending(x => x.Support)
                .ThenBy(x => x.Category, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Results.Ok(metrics);
        })
        .Produces<IReadOnlyList<CategoryQualityResponse>>();

        return app;
    }
}
