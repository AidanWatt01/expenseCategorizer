using System.ComponentModel.DataAnnotations;

namespace Expense.Data.Entities;

public sealed class ExpenseTransaction
{
    public int Id { get; set; }

    public DateTime Date { get; set; }

    [MaxLength(512)]
    public string Description { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    [MaxLength(128)]
    public string? Category { get; set; }

    [MaxLength(128)]
    public string? PredictedCategory { get; set; }

    public float? PredictionScore { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<LabelEvent> LabelEvents { get; set; } = new List<LabelEvent>();
}
