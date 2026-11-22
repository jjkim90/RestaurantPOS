using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Tests.Infrastructure;
using Xunit.Abstractions;

namespace RestaurantPOS.Tests.Services;

public class TableQueryTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(5)]
    [InlineData(50)]
    public async Task 점유_테이블_카드_조회_횟수(int count)
    {
        var counter = new ReaderCounter();
        using var database = new SqliteTestDatabase(counter);
        using var setup = database.CreateContext();
        var store = TestStore.Create(setup);
        for (var i = 0; i < count; i++)
        {
            var table = new Table { SpaceId = store.Table1.SpaceId, TableName = $"점유{i}", TableNumber = i + 3, TableStatus = TableStatus.Occupied };
            var order = new Order { Table = table, OrderNumber = $"T-{i}", OrderDate = DateTime.Now, TotalAmount = store.Kimchi.Price };
            order.OrderDetails.Add(new OrderDetail
            {
                MenuItemId = store.Kimchi.MenuItemId, Quantity = 1, UnitPrice = store.Kimchi.Price,
                SubTotal = store.Kimchi.Price, Status = OrderDetailStatus.Confirmed
            });
            setup.Orders.Add(order);
        }
        await setup.SaveChangesAsync();
        using var work = new UnitOfWork(database.CreateContext());
        var service = new TableService(work);
        await service.GetTablesBySpaceAsync(store.Table1.SpaceId);
        var times = new List<double>();
        for (var sample = 0; sample < 5; sample++)
        {
            counter.Readers = 0;
            var timer = Stopwatch.StartNew();
            var cards = await service.GetTablesBySpaceAsync(store.Table1.SpaceId);
            times.Add(timer.Elapsed.TotalMilliseconds);
            Assert.Equal(count, cards.Count(c => c.CurrentOrderId.HasValue && c.CurrentOrderDetails.Count == 1));
            Assert.Equal(2, counter.Readers);
        }
        output.WriteLine($"Occupied={count}, SQL={counter.Readers}, median_ms={times.Order().ElementAt(2):F2}");
    }

    private sealed class ReaderCounter : DbCommandInterceptor
    {
        public int Readers { get; set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Readers++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
