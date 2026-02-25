using System.Globalization;
using System.Text;
using CsvHelper;
using Expense.Api.Contracts;
using Expense.Data;
using Expense.Data.Entities;
using Expense.ML.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Expense.Api.Endpoints;

public static class TransactionEndpoints
{
    public static IEndpointRouteBuilder MapTransactionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/transactions").WithTags("Transactions");

        group.MapGet("", async (
            ExpenseDbContext db,
            string? filter,
            double? minScore,
            double? maxScore,
            string? category,
            string? search,
            int? page,
            int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var query = db.Transactions.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(filter) && filter.Equals("unlabeled", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.Category == null);
            }

            if (!string.IsNullOrWhiteSpace(filter) && filter.Equals("low-confidence", StringComparison.OrdinalIgnoreCase))
            {
                var threshold = (float)(minScore ?? 0.55d);
                query = query.Where(t => t.Category == null && t.PredictionScore.HasValue && t.PredictionScore < threshold);
            }
            else if (!string.IsNullOrWhiteSpace(filter) && filter.Equals("uncertain", StringComparison.OrdinalIgnoreCase))
            {
                var lowerBound = (float)(minScore ?? 0.35d);
                var upperBound = (float)(maxScore ?? 0.75d);
                if (lowerBound > upperBound)
                {
                    (lowerBound, upperBound) = (upperBound, lowerBound);
                }

                query = query.Where(t =>
                    t.Category == null &&
                    t.PredictionScore.HasValue &&
                    t.PredictionScore >= lowerBound &&
                    t.PredictionScore <= upperBound);
            }
            else if (minScore.HasValue && !maxScore.HasValue)
            {
                var threshold = (float)minScore.Value;
                query = query.Where(t => t.Category == null && t.PredictionScore.HasValue && t.PredictionScore < threshold);
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                query = query.Where(t => t.Category == category || t.PredictedCategory == category);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                query = query.Where(t => EF.Functions.Like(t.Description, $"%{search}%"));
            }

            var actualPage = page.GetValueOrDefault(1) < 1 ? 1 : page.GetValueOrDefault(1);
            var actualPageSize = pageSize.GetValueOrDefault(100);
            actualPageSize = Math.Clamp(actualPageSize, 1, 500);

            var totalCount = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderByDescending(t => t.Date)
                .ThenByDescending(t => t.Id)
                .Skip((actualPage - 1) * actualPageSize)
                .Take(actualPageSize)
                .ToListAsync(cancellationToken);

            var response = items.Select(ToResponse).ToList();
            return Results.Ok(new
            {
                totalCount,
                page = actualPage,
                pageSize = actualPageSize,
                items = response
            });
        })
        .Produces(StatusCodes.Status200OK);

        group.MapGet("/export/csv", async (ExpenseDbContext db, bool? includeUncategorized, CancellationToken cancellationToken) =>
        {
            var includeAll = includeUncategorized ?? true;

            var query = db.Transactions.AsNoTracking().AsQueryable();
            if (!includeAll)
            {
                query = query.Where(t => t.Category != null && t.Category != string.Empty);
            }

            var transactions = await query
                .OrderByDescending(t => t.Date)
                .ThenByDescending(t => t.Id)
                .ToListAsync(cancellationToken);

            var rows = transactions.Select(t => new ExportTransactionRow(
                t.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                t.Description,
                t.Amount,
                t.PredictedCategory,
                t.PredictionScore,
                t.Category,
                ResolveStatus(t))).ToList();

            await using var memory = new MemoryStream();
            await using (var writer = new StreamWriter(memory, Encoding.UTF8, leaveOpen: true))
            await using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
            {
                await csv.WriteRecordsAsync(rows, cancellationToken);
            }

            var bytes = memory.ToArray();
            var filename = $"categorized-transactions-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv";
            return Results.File(bytes, "text/csv", filename);
        });

        group.MapPost("/{id:int}/label", async (
            int id,
            LabelTransactionRequest request,
            ExpenseDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Category))
            {
                return Results.BadRequest("Category is required.");
            }

            var transaction = await db.Transactions.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (transaction is null)
            {
                return Results.NotFound();
            }

            var actionGroupId = CreateActionGroupId();
            var oldCategory = transaction.Category;
            var newCategory = request.Category.Trim();
            transaction.Category = newCategory;

            db.LabelEvents.Add(new LabelEvent
            {
                TransactionId = transaction.Id,
                OldCategory = oldCategory,
                NewCategory = newCategory,
                ChangedAt = DateTime.UtcNow,
                ChangedBy = ResolveChangedBy(request.ChangedBy),
                ActionGroupId = actionGroupId,
                ActionType = "label"
            });

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new TransactionActionResponse(ToResponse(transaction), actionGroupId));
        })
        .Produces<TransactionActionResponse>()
        .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/bulk/label", async (
            BulkLabelRequest request,
            ExpenseDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (request.TransactionIds.Count == 0 || string.IsNullOrWhiteSpace(request.Category))
            {
                return Results.BadRequest("TransactionIds and Category are required.");
            }

            var transactions = await db.Transactions
                .Where(t => request.TransactionIds.Contains(t.Id))
                .ToListAsync(cancellationToken);

            var actionGroupId = CreateActionGroupId();
            foreach (var transaction in transactions)
            {
                var oldCategory = transaction.Category;
                transaction.Category = request.Category.Trim();

                db.LabelEvents.Add(new LabelEvent
                {
                    TransactionId = transaction.Id,
                    OldCategory = oldCategory,
                    NewCategory = transaction.Category,
                    ChangedAt = DateTime.UtcNow,
                    ChangedBy = ResolveChangedBy(request.ChangedBy),
                    ActionGroupId = actionGroupId,
                    ActionType = "bulk-label"
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new BulkActionResponse(transactions.Count, actionGroupId));
        })
        .Produces<BulkActionResponse>();

        group.MapPost("/bulk/confirm", async (
            BulkConfirmRequest request,
            ExpenseDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (request.TransactionIds.Count == 0)
            {
                return Results.BadRequest("TransactionIds are required.");
            }

            var transactions = await db.Transactions
                .Where(t => request.TransactionIds.Contains(t.Id))
                .ToListAsync(cancellationToken);

            var changed = 0;
            var actionGroupId = CreateActionGroupId();
            foreach (var transaction in transactions)
            {
                if (transaction.Category is not null || string.IsNullOrWhiteSpace(transaction.PredictedCategory))
                {
                    continue;
                }

                transaction.Category = transaction.PredictedCategory;
                changed++;

                db.LabelEvents.Add(new LabelEvent
                {
                    TransactionId = transaction.Id,
                    OldCategory = null,
                    NewCategory = transaction.Category,
                    ChangedAt = DateTime.UtcNow,
                    ChangedBy = ResolveChangedBy(request.ChangedBy),
                    ActionGroupId = actionGroupId,
                    ActionType = "bulk-confirm"
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new BulkActionResponse(changed, changed > 0 ? actionGroupId : null));
        })
        .Produces<BulkActionResponse>();

        group.MapPost("/actions/{actionGroupId}/undo", async (
            string actionGroupId,
            UndoActionRequest request,
            ExpenseDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(actionGroupId))
            {
                return Results.BadRequest("ActionGroupId is required.");
            }

            var events = await db.LabelEvents
                .Where(e => e.ActionGroupId == actionGroupId)
                .OrderByDescending(e => e.Id)
                .ToListAsync(cancellationToken);

            if (events.Count == 0)
            {
                return Results.NotFound("Action group not found.");
            }

            var latestByTransaction = events
                .GroupBy(e => e.TransactionId)
                .Select(grouping => grouping.First())
                .ToList();

            var transactions = await db.Transactions
                .Where(t => latestByTransaction.Select(e => e.TransactionId).Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, cancellationToken);

            var undoActionGroupId = CreateActionGroupId();
            var reverted = 0;

            foreach (var labelEvent in latestByTransaction)
            {
                if (!transactions.TryGetValue(labelEvent.TransactionId, out var transaction))
                {
                    continue;
                }

                if (string.Equals(transaction.Category, labelEvent.OldCategory, StringComparison.Ordinal))
                {
                    continue;
                }

                var previousCategory = transaction.Category;
                transaction.Category = labelEvent.OldCategory;
                reverted++;

                db.LabelEvents.Add(new LabelEvent
                {
                    TransactionId = transaction.Id,
                    OldCategory = previousCategory,
                    NewCategory = labelEvent.OldCategory,
                    ChangedAt = DateTime.UtcNow,
                    ChangedBy = ResolveChangedBy(request.ChangedBy),
                    ActionGroupId = undoActionGroupId,
                    ActionType = "undo"
                });
            }

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new UndoActionResponse(reverted, undoActionGroupId, actionGroupId));
        })
        .Produces<UndoActionResponse>()
        .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/predict-missing", async (
            ExpenseDbContext db,
            IExpenseMlService mlService,
            CancellationToken cancellationToken) =>
        {
            var activeModel = await db.ModelVersions.AsNoTracking().FirstOrDefaultAsync(m => m.IsActive, cancellationToken);
            if (activeModel is null)
            {
                return Results.BadRequest("No active model is available.");
            }

            var transactions = await db.Transactions
                .Where(t => t.Category == null)
                .ToListAsync(cancellationToken);

            if (transactions.Count == 0)
            {
                return Results.Ok(new { predictedCount = 0 });
            }

            var predictions = mlService.PredictBatch(
                activeModel.ModelFilePath,
                transactions.Select(t => new BatchPredictionInput(t.Id, t.Description, (float)t.Amount)).ToList())
                .ToDictionary(x => x.Id);

            foreach (var transaction in transactions)
            {
                if (!predictions.TryGetValue(transaction.Id, out var prediction))
                {
                    continue;
                }

                transaction.PredictedCategory = prediction.PredictedCategory;
                transaction.PredictionScore = prediction.Confidence;
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { predictedCount = transactions.Count });
        });

        return app;
    }

    private static string CreateActionGroupId() => Guid.NewGuid().ToString("N");

    private static string ResolveChangedBy(string? changedBy)
    {
        return string.IsNullOrWhiteSpace(changedBy) ? "user" : changedBy.Trim();
    }

    private static TransactionResponse ToResponse(ExpenseTransaction transaction)
    {
        return new TransactionResponse(
            transaction.Id,
            transaction.Date,
            transaction.Description,
            transaction.Amount,
            transaction.PredictedCategory,
            transaction.PredictionScore,
            transaction.Category,
            ResolveStatus(transaction));
    }

    private static string ResolveStatus(ExpenseTransaction transaction)
    {
        if (!string.IsNullOrWhiteSpace(transaction.Category))
        {
            return "Confirmed";
        }

        return string.IsNullOrWhiteSpace(transaction.PredictedCategory) ? "Unlabeled" : "Model Suggested";
    }

    private sealed record ExportTransactionRow(
        string Date,
        string Description,
        decimal Amount,
        string? PredictedCategory,
        float? PredictionScore,
        string? FinalCategory,
        string Status);
}
