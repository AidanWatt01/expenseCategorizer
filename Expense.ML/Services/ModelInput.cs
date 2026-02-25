namespace Expense.ML.Services;

internal sealed class ModelInput
{
    public string Category { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public float Amount { get; set; }
}
