using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Expense.Data.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddExpenseData(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ExpenseDbContext>(options => options.UseSqlite(connectionString));
        return services;
    }
}
