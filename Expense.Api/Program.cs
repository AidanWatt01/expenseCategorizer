using Expense.Api.Endpoints;
using Expense.Api.Services;
using Expense.Data;
using Expense.Data.Extensions;
using Expense.ML.Contracts;
using Expense.ML.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(options =>
{
    options.AddPolicy("UiClients", policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=expense.db";
builder.Services.AddExpenseData(connectionString);

builder.Services.AddSingleton<IExpenseMlService, ExpenseMlService>();
builder.Services.AddSingleton<CsvImportService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ExpenseDbContext>();
    if (db.Database.GetMigrations().Any())
    {
        db.Database.Migrate();
    }
    else
    {
        db.Database.EnsureCreated();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("UiClients");

app.MapGet("/", () => Results.Ok(new
{
    app = "Expense Categorizer API",
    docs = "/swagger"
}));

app.MapImportEndpoints();
app.MapTransactionEndpoints();
app.MapModelEndpoints();
app.MapMetricsEndpoints();
app.MapInsightsEndpoints();

app.Run();

public partial class Program;
