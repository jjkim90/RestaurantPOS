using Microsoft.EntityFrameworkCore;

namespace RestaurantPOS.Data.Context;

public static class RestaurantSchema
{
    public static async Task EnsureCurrentAsync(RestaurantContext context)
    {
        await context.Database.EnsureCreatedAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (context.Database.IsSqlite())
        {
            var columns = await context.Database.SqlQueryRaw<string>(
                "SELECT name AS Value FROM pragma_table_info('PaymentTransactions')").ToListAsync();
            if (!columns.Contains("Provider"))
                await context.Database.ExecuteSqlRawAsync("ALTER TABLE PaymentTransactions ADD Provider TEXT NULL");
        }
        else
        {
            await context.Database.ExecuteSqlRawAsync(
                "IF COL_LENGTH('PaymentTransactions', 'Provider') IS NULL ALTER TABLE PaymentTransactions ADD Provider nvarchar(20) NULL");
        }
        await transaction.CommitAsync();
    }
}
