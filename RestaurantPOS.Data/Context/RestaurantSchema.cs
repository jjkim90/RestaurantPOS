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
        bool upgradeNames;
        if (context.Database.IsSqlite())
        {
            var names = await context.Database.SqlQueryRaw<string>(
                "SELECT name AS Value FROM pragma_table_info('OrderDetails')").ToListAsync();
            upgradeNames = !names.Contains("SoldItemName");
            if (upgradeNames)
                await context.Database.ExecuteSqlRawAsync("ALTER TABLE OrderDetails ADD SoldItemName TEXT NULL");
        }
        else
        {
            upgradeNames = await context.Database.SqlQueryRaw<int>(
                "SELECT CASE WHEN COL_LENGTH('OrderDetails','SoldItemName') IS NULL THEN 1 ELSE 0 END AS Value").SingleAsync() == 1;
            if (upgradeNames)
                await context.Database.ExecuteSqlRawAsync("ALTER TABLE OrderDetails ADD SoldItemName nvarchar(100) NULL");
        }
        if (upgradeNames)
            await context.Database.ExecuteSqlRawAsync(
                "UPDATE OrderDetails SET SoldItemName = (SELECT ItemName FROM MenuItems WHERE MenuItems.MenuItemId = OrderDetails.MenuItemId)");
        await context.Database.ExecuteSqlRawAsync(context.Database.IsSqlite()
            ? "CREATE TABLE IF NOT EXISTS DailyOrderSequences (Day INTEGER PRIMARY KEY, LastNumber INTEGER NOT NULL)"
            : "IF OBJECT_ID('DailyOrderSequences','U') IS NULL CREATE TABLE DailyOrderSequences (Day int PRIMARY KEY, LastNumber int NOT NULL)");
        await transaction.CommitAsync();
    }
}
