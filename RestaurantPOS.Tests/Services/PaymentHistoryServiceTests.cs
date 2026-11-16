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
            Assert.Equal(new DateTime?[] { Noon.AddHours(1), Noon }, items.Select(i => i.PaidAt));
        }

        [Fact]
        public async Task 전날_주문이라도_오늘_결제했으면_오늘_목록에_결제_시각_순서로_나온다()
        {
            var justAfterMidnight = DateTime.Today.AddMinutes(10);
            Seed(s => new[]
            {
                // PaidOrder는 결제 30분 전에 주문한 것으로 만든다 → 전날 23:40 주문, 오늘 00:10 결제
                TestStore.PaidOrder(s.Table1, "Y-031", justAfterMidnight, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-001", Noon, 30000m, "Card")
            });

            var (items, _) = await CreateService().GetPaymentHistoryAsync(Today());

            Assert.Equal(new[] { "T-001", "Y-031" }, items.Select(i => i.OrderNumber));
            var crossing = items[1];
            Assert.Equal(DateTime.Today.AddDays(-1), crossing.OrderDate.Date);
            Assert.Equal(justAfterMidnight, crossing.PaidAt);
        }

        [Fact]
        public async Task 요약은_불러오는_쪽_크기와_상관없이_조건에_맞는_전체를_센다()
        {
            Seed(s => Enumerable.Range(1, 250)
                .Select(i => TestStore.PaidOrder(s.Table1, $"T-{i:D3}", Noon.AddSeconds(i), 1000m, i % 2 == 0 ? "Cash" : "Card"))
                .Append(TestStore.PaidOrder(s.Table2, "T-900", Noon.AddHours(1), 7000m, "Cash", paymentStatus: "Cancelled"))
                .Append(TestStore.PaidOrder(s.Table2, "Y-001", Noon.AddDays(-1), 5000m, "Cash")));

            var filter = Today();
            filter.PageSize = 50;
            var (items, totalCount) = await CreateService().GetPaymentHistoryAsync(filter);
            var summary = await CreateService().GetPaymentHistorySummaryAsync(filter);

            Assert.Equal(50, items.Count);
            Assert.Equal(251, totalCount);
            Assert.Equal(251, summary.OrderCount);
            Assert.Equal(250000m, summary.PaidTotal);
        }

        [Theory]
        [InlineData("T-00", new[] { "T-002", "T-001" })]   // 주문번호 일부
        [InlineData("테이블2", new[] { "T-002" })]            // 테이블 이름
        [InlineData("30,000", new[] { "T-002" })]           // 금액(자릿수 기호 포함)
        [InlineData("20000원", new[] { "T-001" })]           // 금액('원' 포함)
        [InlineData("없는값", new string[0])]
        public async Task 검색어는_주문번호_테이블_금액으로_찾는다(string searchText, string[] expected)
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddMinutes(10), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "X-003", Noon.AddMinutes(20), 9000m, "Card")
            });

            var filter = Today();
            filter.SearchText = searchText;
            var (items, totalCount) = await CreateService().GetPaymentHistoryAsync(filter);
            var summary = await CreateService().GetPaymentHistorySummaryAsync(filter);

            Assert.Equal(expected, items.Select(i => i.OrderNumber));
            Assert.Equal(expected.Length, totalCount);
            Assert.Equal(expected.Length, summary.OrderCount);
        }

        [Fact]
        public async Task 검색은_기간과_결제수단_필터와_함께_적용한다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table1, "T-002", Noon.AddMinutes(10), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "T-003", Noon.AddDays(-1), 30000m, "Card")
            });

            var filter = Today();
            filter.SearchText = "테이블1";
            filter.PaymentMethod = "카드";
            var (items, _) = await CreateService().GetPaymentHistoryAsync(filter);
            var summary = await CreateService().GetPaymentHistorySummaryAsync(filter);

            Assert.Equal(new[] { "T-002" }, items.Select(i => i.OrderNumber));
            Assert.Equal(30000m, summary.PaidTotal);
        }

        [Fact]
        public async Task 건너뛸_행_수를_주면_그_다음부터_이어서_돌려준다()
        {
            Seed(s => Enumerable.Range(1, 7)
                .Select(i => TestStore.PaidOrder(s.Table1, $"T-{i:D3}", Noon.AddMinutes(i), 1000m, "Cash")));

            var filter = Today();
            filter.Offset = 5;
            filter.PageSize = 5;
            var (items, totalCount) = await CreateService().GetPaymentHistoryAsync(filter);

            Assert.Equal(7, totalCount);
            Assert.Equal(new[] { "T-002", "T-001" }, items.Select(i => i.OrderNumber));
        }

        [Fact]
        public async Task 요약은_결제수단_필터를_목록과_똑같이_적용한다()
        {
            Seed(s => new[]
            {
                TestStore.PaidOrder(s.Table1, "T-001", Noon, 20000m, "Cash"),
                TestStore.PaidOrder(s.Table2, "T-002", Noon.AddMinutes(10), 30000m, "Card"),
                TestStore.PaidOrder(s.Table1, "T-003", Noon.AddMinutes(20), 9000m, "Card", paymentStatus: "Cancelled")
            });

            var filter = Today();
            filter.PaymentMethod = "카드";
            var summary = await CreateService().GetPaymentHistorySummaryAsync(filter);

            Assert.Equal(1, summary.OrderCount);
            Assert.Equal(30000m, summary.PaidTotal);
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
