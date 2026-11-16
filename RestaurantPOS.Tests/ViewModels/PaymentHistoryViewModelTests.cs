using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Time;
using RestaurantPOS.WPF.Modules.PaymentHistoryModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>결제 내역 화면의 결제 취소 확인 흐름.</summary>
    public sealed class PaymentHistoryViewModelTests : IDisposable
    {
        private readonly SqliteTestDatabase _database = new();
        private readonly RecordingPrintService _printer = new();
        private readonly FakeDialogService _dialogs = new();
        private readonly FakeToastService _toasts = new();
        private readonly int _orderId;

        public PaymentHistoryViewModelTests()
        {
            using var context = _database.CreateContext();
            var store = TestStore.Create(context);
            var order = TestStore.PaidOrder(store.Table1, "20260101-001", DateTime.Now.AddMinutes(-5), 20000m, "Cash");
            context.Orders.Add(order);
            context.SaveChanges();
            _orderId = order.OrderId;
        }

        public void Dispose() => _database.Dispose();

        private readonly FakeUserPreferences _preferences = new();

        private PaymentHistoryViewModel CreateViewModel(TimeProvider? timeProvider = null) => new(
            new PaymentHistoryService(new UnitOfWork(_database.CreateContext())),
            new OrderService(new UnitOfWork(_database.CreateContext()), _printer),
            _printer,
            new FakePaymentSyncService(),
            _dialogs,
            _toasts,
            null!,
            new BusinessClock(timeProvider ?? TimeProvider.System, _preferences));

        [Fact]
        public async Task 오늘은_영업일_기준이라_자정을_넘긴_새벽에도_저녁_결제가_함께_보인다()
        {
            using (var context = _database.CreateContext())
            {
                var table = context.Tables.First();
                context.Orders.AddRange(
                    TestStore.PaidOrder(table, "EVENING", new DateTime(2026, 11, 14, 23, 30, 0), 30000m, "Card"),
                    TestStore.PaidOrder(table, "AFTER-MIDNIGHT", new DateTime(2026, 11, 15, 0, 20, 0), 20000m, "Cash"),
                    TestStore.PaidOrder(table, "DAWN-BEFORE", new DateTime(2026, 11, 14, 4, 0, 0), 10000m, "Cash"));
                context.SaveChanges();
            }

            var viewModel = CreateViewModel(new FixedTimeProvider(new DateTime(2026, 11, 15, 0, 50, 0)));

            await viewModel.LoadPaymentHistoryAsync();
            Assert.Equal(new[] { "AFTER-MIDNIGHT", "EVENING" }, viewModel.Orders.Select(o => o.Order.OrderNumber));
            Assert.Equal(50000m, viewModel.ResultPaidTotal);
            Assert.Equal("11월 14일 (토)", viewModel.PeriodText);

            await viewModel.OnSelectPeriodAsync("Yesterday");
            Assert.Equal(new[] { "DAWN-BEFORE" }, viewModel.Orders.Select(o => o.Order.OrderNumber));

            // 마감 시각을 자정으로 바꾸면 달력 날짜 기준으로 돌아간다.
            _preferences.BusinessDayCutoffHour = 0;
            await viewModel.OnSelectPeriodAsync("Today");
            Assert.Equal(new[] { "AFTER-MIDNIGHT" }, viewModel.Orders.Select(o => o.Order.OrderNumber));
            Assert.Equal("11월 15일 (일)", viewModel.PeriodText);
        }

        private async Task<PaymentTransactionDTO> PaymentAsync()
        {
            var detail = await new PaymentHistoryService(new UnitOfWork(_database.CreateContext())).GetPaymentHistoryDetailAsync(_orderId);
            return Assert.Single(detail!.PaymentTransactions);
        }

        [Fact]
        public async Task 건수와_합계는_불러온_행이_아니라_조회_조건_전체를_반영한다()
        {
            using (var context = _database.CreateContext())
            {
                var table = context.Tables.First();
                context.Orders.AddRange(Enumerable.Range(1, 249)
                    .Select(i => TestStore.PaidOrder(table, $"20260101-{i + 1:D3}", DateTime.Now.AddMinutes(-5).AddSeconds(-i), 1000m, "Card")));
                context.SaveChanges();
            }

            var viewModel = CreateViewModel();
            await viewModel.LoadPaymentHistoryAsync();

            Assert.True(viewModel.Orders.Count < 250);
            Assert.Equal(250, viewModel.ResultCount);
            Assert.Equal(20000m + 249 * 1000m, viewModel.ResultPaidTotal);
        }

        private static PaymentHistoryDTO HistoryOf(DateTime orderedAt, DateTime? paidAt) => new()
        {
            OrderNumber = "20260101-001",
            OrderDate = orderedAt,
            PaidAt = paidAt
        };

        [Fact]
        public void 목록_행은_결제_시각을_보여_준다()
        {
            var row = new PaymentHistoryRow(HistoryOf(new DateTime(2026, 11, 15, 12, 10, 0), new DateTime(2026, 11, 15, 12, 55, 0)), showDate: false);

            Assert.Equal("12:55", row.TimeText);
            Assert.Equal("주문 2026-11-15 12:10 · 결제 2026-11-15 12:55", row.DetailTimeText);
        }

        [Fact]
        public void 전날_주문을_오늘_결제했으면_하루_조회에서도_날짜를_붙인다()
        {
            var row = new PaymentHistoryRow(HistoryOf(new DateTime(2026, 11, 14, 23, 50, 0), new DateTime(2026, 11, 15, 0, 10, 0)), showDate: false);

            Assert.Equal("11/15 00:10", row.TimeText);
        }

        [Fact]
        public void 여러_날을_조회하면_모든_행에_날짜를_붙인다()
        {
            var row = new PaymentHistoryRow(HistoryOf(new DateTime(2026, 11, 15, 12, 10, 0), new DateTime(2026, 11, 15, 12, 55, 0)), showDate: true);

            Assert.Equal("11/15 12:55", row.TimeText);
        }

        private void SeedExtraOrders(int count)
        {
            using var context = _database.CreateContext();
            var table = context.Tables.First();
            context.Orders.AddRange(Enumerable.Range(1, count)
                .Select(i => TestStore.PaidOrder(table, $"20260101-{i + 1:D3}", DateTime.Now.AddMinutes(-10).AddSeconds(-i), 1000m, "Card")));
            context.SaveChanges();
        }

        [Fact]
        public async Task 결제_전에_취소한_주문은_주문_취소로_보이고_건수와_합계에_섞이지_않으며_영수증을_다시_뽑을_수_없다()
        {
            using (var context = _database.CreateContext())
            {
                var table = context.Tables.First();
                var menu = context.MenuItems.First(m => m.ItemName == "불고기");
                context.Orders.Add(TestStore.VoidedOrder(table, "20260101-900", DateTime.Now.AddMinutes(-2), menu, 2, "고객 변심"));
                context.SaveChanges();
            }

            var viewModel = CreateViewModel();
            await viewModel.LoadPaymentHistoryAsync();

            Assert.Equal(2, viewModel.Orders.Count);
            Assert.Equal("1건 · 주문 취소 1건", viewModel.CountText);
            Assert.Equal(20000m, viewModel.ResultPaidTotal);
            Assert.False(viewModel.HasMore);

            var voided = viewModel.Orders[0];   // 가장 최근에 닫힌 주문
            Assert.Equal(PaymentRowState.Voided, voided.State);
            Assert.Equal("주문 취소", voided.StateText);
            Assert.Equal("24,000원", voided.AmountText);
            Assert.Contains("· 취소 ", voided.DetailTimeText);

            viewModel.SelectedRow = voided;
            Assert.False(viewModel.ReprintReceiptCommand.CanExecute());
            viewModel.SelectedRow = viewModel.Orders[1];
            Assert.True(viewModel.ReprintReceiptCommand.CanExecute());
        }

        [Fact]
        public async Task 검색어를_적용하면_결과와_요약이_함께_좁혀지고_지우면_돌아온다()
        {
            SeedExtraOrders(3);
            var viewModel = CreateViewModel();
            await viewModel.LoadPaymentHistoryAsync();
            Assert.Equal(4, viewModel.ResultCount);

            viewModel.SearchText = "20,000";
            Assert.Equal(4, viewModel.ResultCount); // 입력만으로는 조회하지 않는다
            await viewModel.ApplySearchAsync();

            Assert.Equal("20260101-001", Assert.Single(viewModel.Orders).Order.OrderNumber);
            Assert.Equal("검색 1건", viewModel.CountText);
            Assert.Equal(20000m, viewModel.ResultPaidTotal);

            viewModel.SearchText = string.Empty;
            await viewModel.ApplySearchAsync();
            Assert.Equal(4, viewModel.ResultCount);
            Assert.False(viewModel.IsSearching);
        }

        [Fact]
        public async Task 더_보기는_다음_쪽을_이어_붙이고_끝까지_불러오면_사라진다()
        {
            SeedExtraOrders(119);
            var viewModel = CreateViewModel();

            await viewModel.LoadPaymentHistoryAsync();
            Assert.Equal(50, viewModel.Orders.Count);
            Assert.True(viewModel.HasMore);
            Assert.Equal("120건 중 50건 표시", viewModel.CountText);

            await viewModel.LoadMoreAsync();
            Assert.Equal(100, viewModel.Orders.Count);

            await viewModel.LoadMoreAsync();
            Assert.Equal(120, viewModel.Orders.Count);
            Assert.False(viewModel.HasMore);
            Assert.Equal("120건", viewModel.CountText);
            Assert.Equal(120, viewModel.Orders.Select(o => o.Order.OrderId).Distinct().Count());
            Assert.Equal(20000m + 119 * 1000m, viewModel.ResultPaidTotal);
        }

        [Fact]
        public async Task 펼쳐_본_뒤_결제를_취소해도_보던_행과_선택이_유지된다()
        {
            SeedExtraOrders(119);
            var viewModel = CreateViewModel();
            await viewModel.LoadPaymentHistoryAsync();
            await viewModel.LoadMoreAsync();
            var last = viewModel.Orders[^1];
            viewModel.SelectedRow = last;
            _dialogs.ConfirmAnswers.Enqueue(true);

            await viewModel.CancelPaymentAsync(last.Order.PaymentTransactions.Single());

            Assert.Equal(100, viewModel.Orders.Count);
            Assert.Equal(last.Order.OrderId, viewModel.SelectedRow?.Order.OrderId);
            Assert.Equal(PaymentRowState.Cancelled, viewModel.SelectedRow!.State);
        }

        [Fact]
        public async Task 취소_확인에서_닫기를_고르면_결제가_그대로_남는다()
        {
            _dialogs.ConfirmAnswers.Enqueue(false);

            await CreateViewModel().CancelPaymentAsync(await PaymentAsync());

            Assert.Equal("결제를 취소할까요?", Assert.Single(_dialogs.Confirms));
            Assert.Equal("Completed", (await PaymentAsync()).Status);
            Assert.Empty(_toasts.Shown);
        }

        [Fact]
        public async Task 취소를_확인하면_결제를_취소하고_알린다()
        {
            _dialogs.ConfirmAnswers.Enqueue(true);

            await CreateViewModel().CancelPaymentAsync(await PaymentAsync());

            var payment = await PaymentAsync();
            Assert.Equal("Cancelled", payment.Status);
            Assert.Equal("사용자 요청", payment.CancelReason);
            Assert.Equal("현금 20,000원 결제를 취소했습니다.", Assert.Single(_toasts.Shown).Message);
            Assert.Empty(_dialogs.Alerts);
        }

        [Fact]
        public async Task 이미_취소된_결제는_확인_창도_띄우지_않는다()
        {
            _dialogs.ConfirmAnswers.Enqueue(true);
            await CreateViewModel().CancelPaymentAsync(await PaymentAsync());

            await CreateViewModel().CancelPaymentAsync(await PaymentAsync());

            Assert.Single(_dialogs.Confirms);
        }
    }
}
