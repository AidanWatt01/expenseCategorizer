using Expense.Api.Contracts;
using Expense.Api.Services;
using Expense.Data;
using Expense.Data.Entities;

namespace Expense.Api.Endpoints;

public static class ImportEndpoints
{
    public static IEndpointRouteBuilder MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/import")
            .WithTags("Import")
            .DisableAntiforgery();

        group.MapPost("/preview", async (
            IFormFile file,
            CsvImportService csvImportService,
            CancellationToken cancellationToken = default) =>
        {
            if (file.Length == 0)
            {
                return Results.BadRequest("CSV file is empty.");
            }

            await using var stream = file.OpenReadStream();
            var preview = await csvImportService.PreviewAutoAsync(stream, rowCount: 20, cancellationToken);
            return Results.Ok(preview);
        })
        .Accepts<IFormFile>("multipart/form-data")
        .Produces<CsvPreviewResponse>();

        group.MapPost("/csv", async (
            IFormFile file,
            ExpenseDbContext db,
            CsvImportService csvImportService,
            CancellationToken cancellationToken = default) =>
        {
            if (file.Length == 0)
            {
                return Results.BadRequest("CSV file is empty.");
            }

            await using var stream = file.OpenReadStream();
            var parseResult = await csvImportService.ParseTransactionsAutoAsync(stream, cancellationToken);

            if (parseResult.Rows.Count == 0)
            {
                return Results.BadRequest("No valid transactions were found in the CSV.");
            }

            var transactions = parseResult.Rows.Select(row => new ExpenseTransaction
            {
                Date = row.Date,
                Description = row.Description,
                Amount = row.Amount,
                CreatedAt = DateTime.UtcNow
            });

            db.Transactions.AddRange(transactions);
            await db.SaveChangesAsync(cancellationToken);

            var topReasons = parseResult.SkipReasons
                .OrderByDescending(x => x.Value)
                .Take(5)
                .Select(x => new ImportSkipReason(x.Key, x.Value))
                .ToList();

            return Results.Ok(new ImportResultResponse(parseResult.Rows.Count, parseResult.SkippedCount, topReasons));
        })
        .Accepts<IFormFile>("multipart/form-data")
        .Produces<ImportResultResponse>();

        return app;
    }
}
