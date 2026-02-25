using System.ComponentModel.DataAnnotations;

namespace Expense.Data.Entities;

public sealed class ModelVersion
{
    public int Id { get; set; }

    [MaxLength(64)]
    public string Version { get; set; } = string.Empty;

    public DateTime TrainedAt { get; set; }

    public int TrainingRowCount { get; set; }

    public int CategoryCount { get; set; }

    public double MicroAccuracy { get; set; }

    public double MacroAccuracy { get; set; }

    public double LogLoss { get; set; }

    [MaxLength(512)]
    public string ModelFilePath { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}
