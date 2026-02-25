using Expense.Api.Contracts;
using Expense.Data;
using Expense.Data.Entities;
using Expense.ML.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Expense.Api.Endpoints;

public static class ModelEndpoints
{
    public static IEndpointRouteBuilder MapModelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/model").WithTags("Model");

        group.MapPost("/train", async (
            ExpenseDbContext db,
            IExpenseMlService mlService,
            IWebHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            var labeledTransactions = await db.Transactions
                .AsNoTracking()
                .Where(t => t.Category != null && t.Category != string.Empty)
                .Select(t => new TrainingRow(t.Description, (float)t.Amount, t.Category!))
                .ToListAsync(cancellationToken);

            if (labeledTransactions.Count < 5)
            {
                return Results.BadRequest("At least 5 labeled transactions are required to train a model.");
            }

            var version = DateTime.UtcNow.ToString("yyyy-MM-dd_HHmmss");
            var modelFilePath = Path.Combine(environment.ContentRootPath, "models", $"{version}.zip");

            TrainingResult result;
            try
            {
                result = mlService.TrainAndSave(labeledTransactions, modelFilePath);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }

            await db.ModelVersions
                .Where(m => m.IsActive)
                .ExecuteUpdateAsync(setters => setters.SetProperty(model => model.IsActive, false), cancellationToken);

            var modelVersion = new ModelVersion
            {
                Version = version,
                TrainedAt = DateTime.UtcNow,
                TrainingRowCount = result.TrainingRowCount,
                CategoryCount = result.CategoryCount,
                MicroAccuracy = result.MicroAccuracy,
                MacroAccuracy = result.MacroAccuracy,
                LogLoss = result.LogLoss,
                ModelFilePath = result.ModelFilePath,
                IsActive = true
            };

            db.ModelVersions.Add(modelVersion);
            await db.SaveChangesAsync(cancellationToken);

            var response = new TrainModelResponse(
                modelVersion.Id,
                modelVersion.Version,
                modelVersion.TrainedAt,
                modelVersion.TrainingRowCount,
                modelVersion.CategoryCount,
                modelVersion.MicroAccuracy,
                modelVersion.MacroAccuracy,
                modelVersion.LogLoss,
                result.ConfusionMatrix,
                modelVersion.ModelFilePath);

            return Results.Ok(response);
        })
        .Produces<TrainModelResponse>();

        group.MapGet("/versions", async (ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var versions = await db.ModelVersions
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
                .ToListAsync(cancellationToken);

            return Results.Ok(versions);
        })
        .Produces<IReadOnlyList<ModelVersionResponse>>();

        group.MapPost("/versions/{id:int}/activate", async (int id, ExpenseDbContext db, CancellationToken cancellationToken) =>
        {
            var target = await db.ModelVersions.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
            if (target is null)
            {
                return Results.NotFound();
            }

            if (!File.Exists(target.ModelFilePath))
            {
                return Results.BadRequest("Model artifact file does not exist.");
            }

            await db.ModelVersions
                .Where(m => m.IsActive)
                .ExecuteUpdateAsync(setters => setters.SetProperty(model => model.IsActive, false), cancellationToken);

            target.IsActive = true;
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new { activeModelId = target.Id, target.Version });
        });

        app.MapPost("/api/predict", async (
            PredictRequest request,
            ExpenseDbContext db,
            IExpenseMlService mlService,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Description))
            {
                return Results.BadRequest("Description is required.");
            }

            var activeModel = await db.ModelVersions.AsNoTracking().FirstOrDefaultAsync(m => m.IsActive, cancellationToken);
            if (activeModel is null)
            {
                return Results.BadRequest("No active model is available.");
            }

            var prediction = mlService.Predict(activeModel.ModelFilePath, new PredictionInput(request.Description, request.Amount));
            return Results.Ok(prediction);
        })
        .WithTags("Model")
        .Produces<PredictionResult>();

        return app;
    }
}
