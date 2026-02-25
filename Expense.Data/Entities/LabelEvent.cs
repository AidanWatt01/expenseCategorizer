using System.ComponentModel.DataAnnotations;

namespace Expense.Data.Entities;

public sealed class LabelEvent
{
    public int Id { get; set; }

    public int TransactionId { get; set; }

    public ExpenseTransaction Transaction { get; set; } = null!;

    [MaxLength(128)]
    public string? OldCategory { get; set; }

    [MaxLength(128)]
    public string? NewCategory { get; set; }

    [MaxLength(64)]
    public string ChangedBy { get; set; } = "system";

    [MaxLength(64)]
    public string ActionGroupId { get; set; } = string.Empty;

    [MaxLength(32)]
    public string ActionType { get; set; } = "label";

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
}
