using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;

namespace RestaurantPOS.Tests.Services
{
    /// <summary>결제 내역 조회·필터·집계. 이전 콘솔형 테스트(조회, 동기화 실패 조회, 통계)를 옮기고 검증을 붙였다.</summary>
    public sealed class PaymentHistoryServiceTests : IDisposable
    {
        private static readonly DateTime Noon = DateTime.Today.AddHours(12);

        private readonly SqliteTestDatabase _database = new();

        public void Dispose() => _database.Dispose();

        private PaymentHistoryService CreateService() => new(new UnitOfWork(_database.CreateContext()));

        private void Seed(Func<TestStore, IEnumerable<Core.Entities.Order>> orders)
        {
            using var context = _database.CreateContext();
            var store = TestStore.Create(context);
            context.Orders.AddRange(orders(store));
            context.SaveChanges();
        }

        private static PaymentHistoryFilterDTO Today() => new()
        {
            StartDate = DateTime.Today,
            EndDate = DateTime.Today.AddDays(1).AddTicks(-1)
        };

        [Fact]
        public async Task 기간_안에_결제된_주문만_최근_결제순으로_돌려준다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddHours(1), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "Y-001", Noon.AddDays(-1), 15000m, "Card")
            });

            var (items, totalCount) = await CreateService().GetPaymentHistoryAsync(Today());

            Assert.Equal(2, totalCount);
            Assert.Equal(new[] { "T-002", "T-001" }, items.Select(i => i.OrderNumber));
        }

        [Fact]
        public async Task 결제수단_필터는_화면_값을_저장_값으로_바꾸고_완료된_결제만_본다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddMinutes(10), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "T-003", Noon.AddMinutes(20), 9000m, "Card", paymentStatus: "Cancelled")
            });

            var filter = Today();
            filter.PaymentMethod = "카드";
            var (items, _) = await CreateService().GetPaymentHistoryAsync(filter);

            Assert.Equal(new[] { "T-002" }, items.Select(i => i.OrderNumber));
        }

        [Fact]
        public async Task 동기화_실패_결제만_따로_조회하고_재시도하면_동기화됨으로_바뀐다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddMinutes(5), 30000m, "Card", syncStatus: "Failed")
            });

            var failed = await CreateService().GetFailedSyncTransactionsAsync();
            var single = Assert.Single(failed);
            Assert.Equal(30000m, single.Amount);

            await CreateService().UpdateSyncStatusAsync(single.PaymentTransactionId, "Synced");

            Assert.Empty(await CreateService().GetFailedSyncTransactionsAsync());
        }

        [Fact]
        public async Task 매출_합계와_수단별_매출은_완료된_결제만_더한다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddMinutes(10), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "T-003", Noon.AddMinutes(20), 12000m, "Card"),
                TestStore.PaidOrder(s.Table2, "T-004", Noon.AddMinutes(30), 9000m, "Cash", paymentStatus: "Cancelled")
            });

            var service = CreateService();
            var total = await service.GetTotalSalesAsync(Today());
            var byMethod = await service.GetSalesByPaymentMethodAsync(Today());

            Assert.Equal(62000m, total);
            Assert.Equal(20000m, byMethod["Cash"]);
            Assert.Equal(42000m, byMethod["Card"]);
        }
    }
}
