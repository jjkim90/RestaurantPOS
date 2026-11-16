using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;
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

        private PaymentHistoryViewModel CreateViewModel() => new(
            new PaymentHistoryService(new UnitOfWork(_database.CreateContext())),
            new OrderService(new UnitOfWork(_database.CreateContext()), _printer),
            _printer,
            new FakePaymentSyncService(),
            _dialogs,
            _toasts,
            null!);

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
