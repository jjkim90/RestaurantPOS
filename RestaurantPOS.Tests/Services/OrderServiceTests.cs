using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;

namespace RestaurantPOS.Tests.Services
{
    /// <summary>주문 확정(주방 출력 대상), 결제, 취소·재결제.</summary>
    public sealed class OrderServiceTests : IDisposable
    {
        private readonly FailPaymentSaveInterceptor _failPayments = new();
        private readonly RecordingPrintService _printer = new();
        private readonly SqliteTestDatabase _database;
        private readonly TestStore _store;

        public OrderServiceTests()
        {
            _database = new SqliteTestDatabase(_failPayments);
            using var context = _database.CreateContext();
            _store = TestStore.Create(context);
        }

        public void Dispose() => _database.Dispose();

        private OrderService CreateService() => new(new UnitOfWork(_database.CreateContext()), _printer);

        private static OrderItemDTO Item(MenuItem menu, int quantity) => new()
        {
            MenuItemId = menu.MenuItemId,
            MenuItemName = menu.ItemName,
            Quantity = quantity,
            UnitPrice = menu.Price,
            SubTotal = menu.Price * quantity
        };

        /// <summary>테이블을 사용 중으로 바꾸고 메뉴를 담아 주방까지 보낸 주문을 만든다(화면의 주문 확정과 같은 순서).</summary>
        private async Task<int> CreateConfirmedOrderAsync(Table table, params OrderItemDTO[] items)
        {
            var service = CreateService();
            var order = await service.GetOrCreateActiveOrderAsync(table.TableId);
            await new TableService(new UnitOfWork(_database.CreateContext())).OccupyTableAsync(table.TableId, order.OrderId);
            await service.AddOrderItemsAsync(order.OrderId, items);
            await service.ConfirmPendingItemsAsync(order.OrderId);
            return order.OrderId;
        }

        [Fact]
        public async Task 추가_주문을_확정하면_주방_주문서에는_새로_담은_메뉴만_간다()
        {
            var service = CreateService();
            var order = await service.GetOrCreateActiveOrderAsync(_store.Table1.TableId);

            await service.AddOrderItemsAsync(order.OrderId, new[] { Item(_store.Kimchi, 2), Item(_store.Cola, 1) });
            await service.ConfirmPendingItemsAsync(order.OrderId);
            await service.AddOrderItemsAsync(order.OrderId, new[] { Item(_store.Bulgogi, 1) });
            var confirmed = await service.ConfirmPendingItemsAsync(order.OrderId);

            Assert.Equal(2, _printer.KitchenTickets.Count);
            Assert.Equal(new[] { "김치찌개", "콜라" }, _printer.KitchenTickets[0].Items.Select(i => i.MenuItemName).OrderBy(n => n));

            var addition = _printer.KitchenTickets[1];
            Assert.Equal("불고기", Assert.Single(addition.Items).MenuItemName);
            Assert.Equal(3, addition.Order.OrderDetails.Count); // 주문 전체는 3행이라 추가분임을 알 수 있다

            Assert.Equal(30000m, confirmed.Order.TotalAmount);
            Assert.True(confirmed.Printed);
            Assert.Equal("불고기", Assert.Single(confirmed.SentItems).MenuItemName);
            Assert.Empty(await service.GetPendingOrderDetailsAsync(order.OrderId));
            Assert.Equal(3, (await service.GetConfirmedOrderDetailsAsync(order.OrderId)).Count());
        }

        [Fact]
        public async Task 주방_주문서_출력에_실패해도_주문은_저장하고_실패를_결과로_알린다()
        {
            var service = CreateService();
            var order = await service.GetOrCreateActiveOrderAsync(_store.Table1.TableId);
            await service.AddOrderItemsAsync(order.OrderId, new[] { Item(_store.Kimchi, 2) });
            _printer.KitchenPrintResults.Enqueue(false);

            var result = await service.ConfirmPendingItemsAsync(order.OrderId);

            Assert.False(result.Printed);
            Assert.Equal("김치찌개", Assert.Single(result.SentItems).MenuItemName);
            Assert.Empty(await CreateService().GetPendingOrderDetailsAsync(order.OrderId));
            Assert.Single(await CreateService().GetConfirmedOrderDetailsAsync(order.OrderId));
        }

        [Fact]
        public async Task 확정할_메뉴가_없으면_주방_주문서를_보내지_않는다()
        {
            var service = CreateService();
            var order = await service.GetOrCreateActiveOrderAsync(_store.Table1.TableId);

            await service.ConfirmPendingItemsAsync(order.OrderId);

            Assert.Empty(_printer.KitchenTickets);
        }

        [Fact]
        public async Task 결제하면_주문_테이블_결제기록이_함께_바뀐다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1), Item(_store.Bulgogi, 1));

            var paid = await CreateService().ProcessPaymentAsync(orderId, "Cash");

            Assert.Equal("Completed", paid.Status);
            using var context = _database.CreateContext();
            var order = context.Orders.Include(o => o.PaymentTransactions).Single(o => o.OrderId == orderId);
            Assert.Equal("Completed", order.Status);
            Assert.Equal("Cash", order.PaymentMethod);
            Assert.NotNull(order.PaymentDate);
            Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);

            var payment = Assert.Single(order.PaymentTransactions);
            Assert.Equal(20000m, payment.Amount);
            Assert.Equal("Completed", payment.Status);
            Assert.Equal("Synced", payment.SyncStatus);
        }

        [Fact]
        public async Task 결제_저장이_실패하면_주문_테이블_결제기록이_그대로_남는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            _failPayments.Enabled = true;

            await Assert.ThrowsAnyAsync<Exception>(() => CreateService().ProcessPaymentAsync(orderId, "Card"));

            using var context = _database.CreateContext();
            Assert.Equal("Pending", context.Orders.Single(o => o.OrderId == orderId).Status);
            Assert.Equal(TableStatus.Occupied, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Empty(context.PaymentTransactions);
        }

        [Fact]
        public async Task 취소한_결제를_재결제하면_새_결제가_취소_건을_참조하고_주문이_다시_완료된다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table2, Item(_store.Bulgogi, 2));
            await CreateService().ProcessPaymentAsync(orderId, "Cash");
            int paymentId;
            using (var context = _database.CreateContext())
            {
                paymentId = context.PaymentTransactions.Single().PaymentTransactionId;
            }

            await CreateService().CancelPaymentTransactionAsync(paymentId, "고객 요청");

            using (var context = _database.CreateContext())
            {
                var cancelled = context.PaymentTransactions.Single();
                Assert.Equal("Cancelled", cancelled.Status);
                Assert.Equal("고객 요청", cancelled.CancelReason);
                Assert.NotNull(cancelled.CancelledDate);
                Assert.Equal("Cancelled", context.Orders.Single(o => o.OrderId == orderId).Status);
            }

            var retry = await CreateService().RetryPaymentAsync(paymentId, "Card");

            Assert.Equal(paymentId, retry.ReferenceTransactionId);
            Assert.Equal(24000m, retry.Amount);
            Assert.Equal("Card", retry.PaymentMethod);
            using (var context = _database.CreateContext())
            {
                Assert.Equal("Completed", context.Orders.Single(o => o.OrderId == orderId).Status);
                Assert.Equal(2, context.PaymentTransactions.Count());
            }

            // 같은 취소 건은 두 번 재결제할 수 없다.
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().RetryPaymentAsync(paymentId, "Cash"));
        }

        [Fact]
        public async Task 완료되지_않은_결제는_취소할_수_없다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Cola, 1));
            await CreateService().ProcessPaymentAsync(orderId, "Cash");
            int paymentId;
            using (var context = _database.CreateContext())
            {
                paymentId = context.PaymentTransactions.Single().PaymentTransactionId;
            }

            await CreateService().CancelPaymentTransactionAsync(paymentId, "첫 취소");

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelPaymentTransactionAsync(paymentId, "두 번째 취소"));
        }
    }
}
