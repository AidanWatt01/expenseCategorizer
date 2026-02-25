using Expense.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Expense.Data;

public sealed class ExpenseDbContext(DbContextOptions<ExpenseDbContext> options) : DbContext(options)
{
    public DbSet<ExpenseTransaction> Transactions => Set<ExpenseTransaction>();

    public DbSet<ModelVersion> ModelVersions => Set<ModelVersion>();

    public DbSet<LabelEvent> LabelEvents => Set<LabelEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExpenseTransaction>(entity =>
        {
            entity.HasIndex(t => t.Date);
            entity.HasIndex(t => t.Category);
            entity.HasIndex(t => t.PredictedCategory);
            entity.Property(t => t.Amount).HasColumnType("decimal(18,2)");
            entity.Property(t => t.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        });

        modelBuilder.Entity<ModelVersion>(entity =>
        {
            entity.HasIndex(m => m.Version).IsUnique();
        });

        modelBuilder.Entity<LabelEvent>(entity =>
        {
            entity.HasIndex(e => e.TransactionId);
            entity.HasIndex(e => e.ActionGroupId);
            entity.HasOne(e => e.Transaction)
                .WithMany(t => t.LabelEvents)
                .HasForeignKey(e => e.TransactionId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
