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
        private readonly FailSaveInterceptor _failSaves = new();
        private readonly RecordingPrintService _printer = new();
        private readonly SqliteTestDatabase _database;
        private readonly TestStore _store;

        public OrderServiceTests()
        {
            _database = new SqliteTestDatabase(_failPayments, _failSaves);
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

        [Theory]
        [InlineData("ordinary-key", false)]
        [InlineData("demo_pay_legacy", true)]
        public async Task 원거래_제공자에_따라_키_없는_환불을_판단한다(string key, bool allowed)
        {
            using var context = _database.CreateContext();
            var order = TestStore.PaidOrder(_store.Table1, "legacy", DateTime.Now, 8000m, "Card");
            var payment = order.PaymentTransactions.Single();
            payment.Provider = null;
            payment.PaymentKey = key;
            context.Orders.Add(order);
            await context.SaveChangesAsync();
            if (allowed)
                Assert.True(await CreateService().CancelPaymentTransactionAsync(payment.PaymentTransactionId, "요청"));
            else
                await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelPaymentTransactionAsync(payment.PaymentTransactionId, "요청"));
            await context.Entry(payment).ReloadAsync();
            Assert.Equal(allowed ? "Cancelled" : "Completed", payment.Status);
        }

        [Fact]
        public async Task 승인_뒤_저장_실패하면_다른_결제를_막고_기존_승인으로_복구한다()
        {
            var id = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            var gateway = new ApprovedGateway();
            var service = new OrderService(new UnitOfWork(_database.CreateContext()), _printer, gateway);
            await service.BeginCardApprovalAsync(id, null, "request", "gateway-key", 8000);
            _failPayments.Enabled = true;
            await Assert.ThrowsAnyAsync<Exception>(() => service.ProcessPaymentAsync(id, "Card", "gateway-key", "tx"));
            _failPayments.Enabled = false;
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ProcessPaymentAsync(id, "Cash"));
            Assert.True(await service.RecoverCardApprovalAsync(id));
            Assert.False(await service.RecoverCardApprovalAsync(id));
            var recorded = await service.ProcessPaymentAsync(id, "Card", "gateway-key", "tx");
            Assert.Single(recorded.PaymentTransactions!);
            using var db = _database.CreateContext();
            Assert.Equal("Completed", Assert.Single(db.PaymentTransactions).Status);
        }

        private sealed class ApprovedGateway : RestaurantPOS.Core.Interfaces.ITossPaymentsService
        {
            public Task<RestaurantPOS.Core.DTOs.TossPayments.PaymentResponseDto> GetPaymentAsync(string key) =>
                Task.FromResult(new RestaurantPOS.Core.DTOs.TossPayments.PaymentResponseDto
                    { PaymentKey = key, OrderId = "request", TotalAmount = 8000, Status = "DONE", LastTransactionKey = "tx" });
            public Task<RestaurantPOS.Core.DTOs.TossPayments.PaymentResponseDto> ConfirmPaymentAsync(string key, string id, decimal amount) => throw new NotSupportedException();
            public Task<RestaurantPOS.Core.DTOs.TossPayments.PaymentResponseDto> CancelPaymentAsync(string key, string reason, decimal? amount)
            {
                CancelledKeys.Add(key);
                return Task.FromResult(new RestaurantPOS.Core.DTOs.TossPayments.PaymentResponseDto
                    { PaymentKey = key, Status = "CANCELED", TotalAmount = amount ?? 0 });
            }
            public bool IsAvailable => true;
            public List<string> CancelledKeys { get; } = new();
        }

        [Fact]
        public async Task 토스_거래는_승인_서버를_쓸_수_있을_때만_토스에_취소를_요청한다()
        {
            using var context = _database.CreateContext();
            var order = TestStore.PaidOrder(_store.Table1, "toss", DateTime.Now, 8000m, "Card");
            var payment = order.PaymentTransactions.Single();
            payment.Provider = "Toss";
            payment.PaymentKey = "tgen_toss_key";
            context.Orders.Add(order);
            await context.SaveChangesAsync();

            var demo = new OrderService(new UnitOfWork(_database.CreateContext()), _printer, new FakeTossPaymentsService());
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => demo.CancelPaymentTransactionAsync(payment.PaymentTransactionId, "요청"));
            Assert.Contains("토스 모드", refused.Message);
            await context.Entry(payment).ReloadAsync();
            Assert.Equal("Completed", payment.Status);

            var gateway = new ApprovedGateway();
            Assert.True(await new OrderService(new UnitOfWork(_database.CreateContext()), _printer, gateway)
                .CancelPaymentTransactionAsync(payment.PaymentTransactionId, "요청"));
            Assert.Equal(["tgen_toss_key"], gateway.CancelledKeys);
            await context.Entry(payment).ReloadAsync();
            Assert.Equal("Cancelled", payment.Status);
        }

        [Fact]
        public async Task 데모_결제_API로는_남은_토스_승인을_조회하지_않는다()
        {
            var id = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            var service = new OrderService(new UnitOfWork(_database.CreateContext()), _printer, new FakeTossPaymentsService());
            await service.BeginCardApprovalAsync(id, null, "request", "gateway-key", 8000);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecoverCardApprovalAsync(id));
            using var db = _database.CreateContext();
            Assert.Equal("Approving", Assert.Single(db.PaymentTransactions).SyncStatus);
        }

        [Fact]
        public async Task 주방_확정_저장_실패를_재시도해도_한_번만_추가한다()
        {
            var service = CreateService();
            var items = new[] { Item(_store.Kimchi, 2) };
            _failSaves.When = db => db.ChangeTracker.Entries<OrderDetail>().Any(e =>
                e.State == EntityState.Modified && e.Entity.Status == OrderDetailStatus.Confirmed);
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SendToKitchenAsync(_store.Table1.TableId, 0, items));
            using var check = _database.CreateContext();
            Assert.Empty(check.Orders);
            Assert.Equal(TableStatus.Available, check.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Empty(_printer.KitchenTickets);
            _failSaves.When = null;
            var sent = await service.SendToKitchenAsync(_store.Table1.TableId, 0, items);
            Assert.Equal(2, Assert.Single(sent.Order.OrderDetails).Quantity);
            Assert.Single(_printer.KitchenTickets);
        }

        [Fact]
        public async Task 메뉴를_개명하고_삭제해도_과거_영수증의_판매명이_남는다()
        {
            var id = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            await CreateService().ProcessPaymentAsync(id, "Cash");
            using var db = _database.CreateContext();
            var menu = db.MenuItems.Single(m => m.MenuItemId == _store.Kimchi.MenuItemId);
            menu.ItemName = "새 이름";
            menu.IsDeleted = true;
            await db.SaveChangesAsync();
            using var work = new UnitOfWork(_database.CreateContext());
            var history = new PaymentHistoryService(work);
            var (rows, _) = await history.GetPaymentHistoryAsync(new PaymentHistoryFilterDTO());
            Assert.Equal("김치찌개", Assert.Single(Assert.Single(rows).OrderDetails).MenuItemName);
            var detail = await history.GetPaymentHistoryDetailAsync(id);
            Assert.Equal(8000m, Assert.Single(detail!.OrderDetails).SubTotal);
        }

        [Fact]
        public async Task 기존_999번_이후_두_연결이_동시에_서로_다른_번호를_발급한다()
        {
            var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid():N}.db");
            var options = new DbContextOptionsBuilder<RestaurantPOS.Data.Context.RestaurantContext>()
                .UseSqlite($"Data Source={file};Pooling=False").Options;
            try
            {
                using var db = new RestaurantPOS.Data.Context.RestaurantContext(options);
                await db.Database.EnsureCreatedAsync();
                var store = TestStore.Create(db);
                var date = DateTime.Now;
                var prefix = date.ToString("yyyyMMdd") + "-";
                db.Add(TestStore.PaidOrder(store.Table1, prefix + "999", date, 1000, "Cash"));
                await db.SaveChangesAsync();
                using var gate = new System.Threading.Barrier(2);
                Task<string> Create(int tableId) => Task.Run(async () =>
                {
                    using var work = new UnitOfWork(new RestaurantPOS.Data.Context.RestaurantContext(options));
                    gate.SignalAndWait(TimeSpan.FromSeconds(10));
                    var created = await new OrderService(work, _printer).GetOrCreateActiveOrderAsync(tableId);
                    return created.OrderNumber;
                });
                var numbers = await Task.WhenAll(Create(store.Table1.TableId), Create(store.Table2.TableId));
                Assert.Equal(new[] { prefix + "1000", prefix + "1001" }, numbers.Order());
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        private List<OrderDetail> DetailsOf(int orderId)
        {
            using var context = _database.CreateContext();
            return context.OrderDetails.Include(d => d.MenuItem).Where(d => d.OrderId == orderId).OrderBy(d => d.OrderDetailId).ToList();
        }

        private int DetailId(int orderId, MenuItem menu) =>
            DetailsOf(orderId).Single(d => d.MenuItemId == menu.MenuItemId && d.Status == OrderDetailStatus.Confirmed).OrderDetailId;

        [Fact]
        public async Task 일부_수량만_취소하면_남은_행과_사유가_적힌_취소_행으로_나뉘고_합계가_줄어든다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));

            var result = await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Kimchi), 1, "고객 변심");

            var details = DetailsOf(orderId);
            Assert.Equal(3, details.Count);
            var remaining = details.Single(d => d.MenuItemId == _store.Kimchi.MenuItemId && d.Status == OrderDetailStatus.Confirmed);
            Assert.Equal(1, remaining.Quantity);
            Assert.Equal(8000m, remaining.SubTotal);
            var cancelled = details.Single(d => d.Status == OrderDetailStatus.Cancelled);
            Assert.Equal(1, cancelled.Quantity);
            Assert.Equal(8000m, cancelled.SubTotal);
            Assert.Equal("고객 변심", cancelled.Note);

            Assert.Equal(10000m, result.Order.TotalAmount);
            using (var context = _database.CreateContext())
            {
                Assert.Equal(10000m, context.Orders.Single(o => o.OrderId == orderId).TotalAmount);
            }

            // 주방에는 취소한 메뉴만, 사유와 함께 간다.
            var ticket = Assert.Single(_printer.KitchenCancels);
            var item = Assert.Single(ticket.Items);
            Assert.Equal("김치찌개", item.MenuItemName);
            Assert.Equal(1, item.Quantity);
            Assert.Equal("고객 변심", ticket.Reason);
            Assert.True(result.Printed);
            Assert.Equal(cancelled.OrderDetailId, Assert.Single(result.SentItems).OrderDetailId);
        }

        [Fact]
        public async Task 전량을_취소하면_그_행이_취소로_바뀌고_새_행은_생기지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));

            var result = await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Cola), 1, "주문 실수");

            var details = DetailsOf(orderId);
            Assert.Equal(2, details.Count);
            Assert.Equal(OrderDetailStatus.Cancelled, details.Single(d => d.MenuItemId == _store.Cola.MenuItemId).Status);
            Assert.Equal(16000m, result.Order.TotalAmount);
        }

        [Fact]
        public async Task 취소한_메뉴는_테이블_카드_요약과_결제_금액에서_빠진다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));
            await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Kimchi), 1, "고객 변심");
            await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Cola), 1, "품절");

            var tables = await new TableService(new UnitOfWork(_database.CreateContext())).GetTablesBySpaceAsync(_store.Table1.SpaceId);
            var card = tables.Single(t => t.TableId == _store.Table1.TableId);
            Assert.Equal(8000m, card.CurrentOrderAmount);
            var line = Assert.Single(card.CurrentOrderDetails!);
            Assert.Equal("김치찌개", line.MenuItemName);
            Assert.Equal(1, line.Quantity);

            var paid = await CreateService().ProcessPaymentAsync(orderId, "Cash");
            Assert.Equal(8000m, paid.TotalAmount);
            using var context = _database.CreateContext();
            Assert.Equal(8000m, context.PaymentTransactions.Single().Amount);
        }

        [Fact]
        public async Task 취소한_뒤_추가_주문을_보내도_합계에_취소분이_다시_들어가지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2));
            await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Kimchi), 1, "고객 변심");

            var service = CreateService();
            await service.AddOrderItemsAsync(orderId, new[] { Item(_store.Cola, 1) });
            var sent = await service.ConfirmPendingItemsAsync(orderId);

            Assert.Equal(10000m, sent.Order.TotalAmount);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public async Task 취소_수량은_1부터_주문_수량까지만_받는다(int quantity)
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2));

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Kimchi), quantity, "고객 변심"));

            Assert.Equal(2, Assert.Single(DetailsOf(orderId)).Quantity);
            Assert.Empty(_printer.KitchenCancels);
        }

        [Fact]
        public async Task 사유가_없거나_이미_취소했거나_결제가_끝난_주문의_메뉴는_취소하지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1), Item(_store.Cola, 1));
            var kimchiId = DetailId(orderId, _store.Kimchi);
            var colaId = DetailId(orderId, _store.Cola);

            await Assert.ThrowsAsync<ArgumentException>(() => CreateService().CancelOrderItemAsync(kimchiId, 1, " "));

            await CreateService().CancelOrderItemAsync(kimchiId, 1, "고객 변심");
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelOrderItemAsync(kimchiId, 1, "고객 변심"));

            await CreateService().ProcessPaymentAsync(orderId, "Cash");
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelOrderItemAsync(colaId, 1, "고객 변심"));
            Assert.Single(_printer.KitchenCancels);
        }

        [Fact]
        public async Task 취소_저장이_중간에_실패하면_아무것도_바뀌지_않고_다음_저장에도_섞이지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2));
            var service = CreateService();   // 같은 컨텍스트로 실패와 그다음 작업을 이어서 한다(앱과 같은 조건)
            _failSaves.When = context => context.ChangeTracker.Entries<Order>().Any(e => e.State == EntityState.Modified);

            await Assert.ThrowsAnyAsync<Exception>(() => service.CancelOrderItemAsync(DetailId(orderId, _store.Kimchi), 1, "고객 변심"));

            _failSaves.When = null;
            var detail = Assert.Single(DetailsOf(orderId));
            Assert.Equal(2, detail.Quantity);
            Assert.Equal(OrderDetailStatus.Confirmed, detail.Status);
            Assert.Empty(_printer.KitchenCancels);

            // 실패한 변경이 컨텍스트에 남아 있었다면 이 저장 때 함께 들어간다.
            await service.AddOrderItemsAsync(orderId, new[] { Item(_store.Cola, 1) });
            await service.ConfirmPendingItemsAsync(orderId);
            var details = DetailsOf(orderId);
            Assert.Equal(2, details.Count);
            Assert.DoesNotContain(details, d => d.Status == OrderDetailStatus.Cancelled);
            Assert.Equal(2, details.Single(d => d.MenuItemId == _store.Kimchi.MenuItemId).Quantity);
        }

        private TableStatus StatusOf(Table table)
        {
            using var context = _database.CreateContext();
            return context.Tables.Single(t => t.TableId == table.TableId).TableStatus;
        }

        [Fact]
        public async Task 테이블을_옮기면_주문과_두_테이블_상태가_함께_바뀌고_주방에_알린다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));
            await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Cola), 1, "품절");

            var result = await CreateService().MoveOrderAsync(orderId, _store.Table2.TableId);

            Assert.Equal("테이블1", result.FromTableName);
            Assert.Equal("테이블2", result.ToTableName);
            Assert.False(result.Merged);
            Assert.True(result.Printed);
            Assert.Equal("테이블2", result.Order.TableName);
            Assert.Equal(TableStatus.Available, StatusOf(_store.Table1));
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table2));
            using (var context = _database.CreateContext())
            {
                var order = context.Orders.Single(o => o.OrderId == orderId);
                Assert.Equal(_store.Table2.TableId, order.TableId);
                Assert.Equal(16000m, order.TotalAmount);
            }

            // 주방 주문서에는 살아 있는 메뉴만 찍힌다(취소한 콜라는 빠진다).
            var ticket = Assert.Single(_printer.TableChanges);
            Assert.Equal(("테이블1", "테이블2"), (ticket.From, ticket.To));
            Assert.Equal("김치찌개", Assert.Single(ticket.Items).MenuItemName);

            // 옮긴 테이블에서 주문이 이어진다.
            Assert.Null(await CreateService().GetActiveOrderByTableIdAsync(_store.Table1.TableId));
            Assert.Equal(orderId, (await CreateService().GetActiveOrderByTableIdAsync(_store.Table2.TableId))!.OrderId);
        }

        [Fact]
        public async Task 고르는_사이에_대상_테이블이_사용_중이_되면_옮기지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            var otherOrderId = await CreateConfirmedOrderAsync(_store.Table2, Item(_store.Cola, 1));

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().MoveOrderAsync(orderId, _store.Table2.TableId));

            Assert.Contains("이미 사용 중", error.Message);
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table1));
            using var context = _database.CreateContext();
            Assert.Equal(_store.Table1.TableId, context.Orders.Single(o => o.OrderId == orderId).TableId);
            Assert.Equal(_store.Table2.TableId, context.Orders.Single(o => o.OrderId == otherOrderId).TableId);
            Assert.Empty(_printer.TableChanges);
        }

        [Fact]
        public async Task 합석하면_메뉴가_대상_주문으로_모이고_원래_주문은_닫히고_원래_테이블은_빈다()
        {
            var fromOrderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));
            await CreateService().CancelOrderItemAsync(DetailId(fromOrderId, _store.Cola), 1, "품절");
            var toOrderId = await CreateConfirmedOrderAsync(_store.Table2, Item(_store.Bulgogi, 1));

            var result = await CreateService().MoveOrderAsync(fromOrderId, _store.Table2.TableId, allowMerge: true);

            Assert.True(result.Merged);
            Assert.Equal(toOrderId, result.Order.OrderId);
            Assert.Equal(28000m, result.Order.TotalAmount);              // 불고기 12,000 + 김치찌개 16,000 (취소한 콜라 제외)
            Assert.Equal(3, DetailsOf(toOrderId).Count);                 // 취소 기록도 함께 따라간다
            Assert.Empty(DetailsOf(fromOrderId));
            Assert.Equal(TableStatus.Available, StatusOf(_store.Table1));
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table2));
            using (var context = _database.CreateContext())
            {
                var closed = context.Orders.Single(o => o.OrderId == fromOrderId);
                Assert.Equal("Cancelled", closed.Status);
                Assert.Equal(0m, closed.TotalAmount);
                Assert.Equal(28000m, context.Orders.Single(o => o.OrderId == toOrderId).TotalAmount);
            }

            // 주방에는 자리를 옮긴 살아 있는 메뉴만 알린다.
            var ticket = Assert.Single(_printer.TableChanges);
            Assert.True(ticket.Merged);
            Assert.Equal(("테이블1", "테이블2"), (ticket.From, ticket.To));
            Assert.Equal("김치찌개", Assert.Single(ticket.Items).MenuItemName);

            // 합친 주문은 한 번에 결제된다.
            var paid = await CreateService().ProcessPaymentAsync(toOrderId, "Card");
            Assert.Equal(28000m, paid.TotalAmount);
        }

        [Fact]
        public async Task 합석을_고른_사이에_대상_테이블이_비었으면_그냥_옮긴다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));

            var result = await CreateService().MoveOrderAsync(orderId, _store.Table2.TableId, allowMerge: true);

            Assert.False(result.Merged);
            Assert.Equal(orderId, result.Order.OrderId);
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table2));
        }

        [Fact]
        public async Task 합석_저장이_중간에_실패하면_두_주문과_두_테이블이_모두_그대로다()
        {
            var fromOrderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2));
            var toOrderId = await CreateConfirmedOrderAsync(_store.Table2, Item(_store.Bulgogi, 1));
            // 메뉴를 옮기는 첫 저장은 통과시키고, 주문과 테이블을 닫는 두 번째 저장에서 실패시킨다.
            _failSaves.When = context => context.ChangeTracker.Entries<Order>().Any(e => e.State == EntityState.Modified);

            await Assert.ThrowsAnyAsync<Exception>(() => CreateService().MoveOrderAsync(fromOrderId, _store.Table2.TableId, allowMerge: true));

            _failSaves.When = null;
            Assert.Single(DetailsOf(fromOrderId));
            Assert.Single(DetailsOf(toOrderId));
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table1));
            using var context = _database.CreateContext();
            Assert.Equal("Pending", context.Orders.Single(o => o.OrderId == fromOrderId).Status);
            Assert.Equal(16000m, context.Orders.Single(o => o.OrderId == fromOrderId).TotalAmount);
            Assert.Equal(12000m, context.Orders.Single(o => o.OrderId == toOrderId).TotalAmount);
            Assert.Empty(_printer.TableChanges);
        }

        [Fact]
        public async Task 같은_테이블이나_쓸_수_없는_테이블이나_결제가_끝난_주문은_옮기지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().MoveOrderAsync(orderId, _store.Table1.TableId));

            using (var context = _database.CreateContext())
            {
                context.Tables.Single(t => t.TableId == _store.Table2.TableId).TableStatus = TableStatus.Reserved;
                context.SaveChanges();
            }

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().MoveOrderAsync(orderId, _store.Table2.TableId));
            Assert.Equal(TableStatus.Reserved, StatusOf(_store.Table2));

            await CreateService().ProcessPaymentAsync(orderId, "Cash");
            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().MoveOrderAsync(orderId, _store.Table2.TableId));
        }

        [Fact]
        public async Task 테이블_이동_저장이_실패하면_주문과_두_테이블이_모두_그대로다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            _failSaves.When = context => context.ChangeTracker.Entries<Table>().Any(e => e.State == EntityState.Modified);

            await Assert.ThrowsAnyAsync<Exception>(() => CreateService().MoveOrderAsync(orderId, _store.Table2.TableId));

            _failSaves.When = null;
            Assert.Equal(TableStatus.Occupied, StatusOf(_store.Table1));
            Assert.Equal(TableStatus.Available, StatusOf(_store.Table2));
            using var context = _database.CreateContext();
            Assert.Equal(_store.Table1.TableId, context.Orders.Single(o => o.OrderId == orderId).TableId);
            Assert.Empty(_printer.TableChanges);
        }

        [Fact]
        public async Task 주문을_취소하면_메뉴와_주문과_테이블이_함께_닫히고_보낸_메뉴만_취소_주문서로_간다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2), Item(_store.Cola, 1));
            await CreateService().CancelOrderItemAsync(DetailId(orderId, _store.Cola), 1, "품절");
            await CreateService().AddOrderItemsAsync(orderId, new[] { Item(_store.Bulgogi, 1) });   // 아직 주방으로 보내지 않은 메뉴
            _printer.KitchenCancels.Clear();

            var result = await CreateService().CancelOrderAsync(orderId, "고객 변심");

            var details = DetailsOf(orderId);
            Assert.All(details, d => Assert.Equal(OrderDetailStatus.Cancelled, d.Status));
            Assert.Equal("품절", details.Single(d => d.MenuItemId == _store.Cola.MenuItemId).Note);         // 먼저 취소한 사유는 그대로
            Assert.Equal("고객 변심", details.Single(d => d.MenuItemId == _store.Kimchi.MenuItemId).Note);
            using (var context = _database.CreateContext())
            {
                var order = context.Orders.Single(o => o.OrderId == orderId);
                Assert.Equal("Cancelled", order.Status);
                Assert.Equal(0m, order.TotalAmount);
                Assert.Null(order.PaymentDate);
                Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            }

            // 주방이 이미 받은 김치찌개만 취소 주문서에 찍힌다.
            var ticket = Assert.Single(_printer.KitchenCancels);
            Assert.Equal("김치찌개", Assert.Single(ticket.Items).MenuItemName);
            Assert.Equal("고객 변심", ticket.Reason);
            Assert.True(result.Printed);
            Assert.Null(await CreateService().GetActiveOrderByTableIdAsync(_store.Table1.TableId));
        }

        [Fact]
        public async Task 주문_취소_저장이_실패하면_메뉴와_주문과_테이블이_모두_그대로다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 2));
            _failSaves.When = context => context.ChangeTracker.Entries<Table>().Any(e => e.State == EntityState.Modified);

            await Assert.ThrowsAnyAsync<Exception>(() => CreateService().CancelOrderAsync(orderId, "고객 변심"));

            _failSaves.When = null;
            Assert.Equal(OrderDetailStatus.Confirmed, Assert.Single(DetailsOf(orderId)).Status);
            using var context = _database.CreateContext();
            Assert.Equal("Pending", context.Orders.Single(o => o.OrderId == orderId).Status);
            Assert.Equal(16000m, context.Orders.Single(o => o.OrderId == orderId).TotalAmount);
            Assert.Equal(TableStatus.Occupied, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Empty(_printer.KitchenCancels);
        }

        [Fact]
        public async Task 결제가_끝난_주문은_취소하지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            await CreateService().ProcessPaymentAsync(orderId, "Cash");

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelOrderAsync(orderId, "고객 변심"));

            using var context = _database.CreateContext();
            Assert.Equal("Completed", context.Orders.Single(o => o.OrderId == orderId).Status);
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
        public async Task 결제_저장이_실패한_뒤_같은_컨텍스트로_다른_저장을_해도_실패한_결제가_섞이지_않는다()
        {
            var orderId = await CreateConfirmedOrderAsync(_store.Table1, Item(_store.Kimchi, 1));
            var service = CreateService();   // 앱처럼 한 컨텍스트로 이어서 쓴다
            _failPayments.Enabled = true;
            await Assert.ThrowsAnyAsync<Exception>(() => service.ProcessPaymentAsync(orderId, "Card"));
            _failPayments.Enabled = false;

            await service.AddOrderItemsAsync(orderId, new[] { Item(_store.Cola, 1) });
            await service.ConfirmPendingItemsAsync(orderId);

            using var context = _database.CreateContext();
            Assert.Empty(context.PaymentTransactions);
            Assert.Equal("Pending", context.Orders.Single(o => o.OrderId == orderId).Status);
            Assert.Equal(TableStatus.Occupied, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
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

            Assert.False(await CreateService().CanRetryPaymentAsync(paymentId));
            using var readContext = new UnitOfWork(_database.CreateContext());
            var history = await new PaymentHistoryService(readContext).GetPaymentHistoryDetailAsync(orderId);
            Assert.False(history!.PaymentTransactions.Single(p => p.PaymentTransactionId == paymentId).CanRetry);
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
