using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>결제 오버레이: 현금 키패드와 카드 결과 처리.</summary>
    public sealed class PaymentViewModelTests
    {
        private readonly FakeCardPaymentUi _card = new();
        private readonly List<object?> _closedWith = new();

        private PaymentViewModel Create(decimal total)
        {
            var viewModel = new PaymentViewModel(_card)
            {
                Order = new OrderDTO { OrderId = 1, OrderNumber = "20260101-001", TableName = "테이블1", TotalAmount = total }
            };
            viewModel.CloseRequested += (_, e) => _closedWith.Add(e.Result);
            return viewModel;
        }

        [Fact]
        public void 받은_금액은_결제_금액으로_시작하고_키패드를_누르면_새로_입력한다()
        {
            var viewModel = Create(23000m);
            Assert.Equal(23000m, viewModel.ReceivedAmount);

            foreach (var key in new[] { "1", "0", "0", "0", "0" })
            {
                viewModel.KeyCommand.Execute(key);
            }

            Assert.Equal(10000m, viewModel.ReceivedAmount);
            Assert.True(viewModel.IsShort);
            Assert.Equal(13000m, viewModel.ShortageAmount);
            Assert.False(viewModel.CompleteCashCommand.CanExecute());
        }

        [Fact]
        public void 빠른_금액을_더해_받으면_거스름돈과_함께_현금_결과로_닫힌다()
        {
            var viewModel = Create(23000m);
            viewModel.KeyCommand.Execute("1");
            viewModel.KeyCommand.Execute("0");
            viewModel.KeyCommand.Execute("0");
            viewModel.KeyCommand.Execute("0");
            viewModel.KeyCommand.Execute("0");
            viewModel.AddAmountCommand.Execute("50000");

            Assert.Equal(60000m, viewModel.ReceivedAmount);
            Assert.Equal(37000m, viewModel.ChangeAmount);

            viewModel.CompleteCashCommand.Execute();

            var outcome = Assert.IsType<PaymentOutcome>(Assert.Single(_closedWith));
            Assert.Equal(new PaymentOutcome("Cash", null, null, 23000m, 60000m, 37000m), outcome);
        }

        [Fact]
        public void 카드_승인에_성공하면_결제_키와_함께_카드_결과로_닫힌다()
        {
            var viewModel = Create(18000m);
            viewModel.SelectCardCommand.Execute();

            viewModel.StartCardCommand.Execute();

            var outcome = Assert.IsType<PaymentOutcome>(Assert.Single(_closedWith));
            Assert.Equal("Card", outcome.Method);
            Assert.Equal("demo_pay_test", outcome.PaymentKey);
            Assert.Equal(18000m, outcome.Amount);
        }

        [Fact]
        public void 카드_결제를_취소하면_닫지_않고_다시_시도하도록_안내한다()
        {
            _card.Result = CardPaymentResult.Cancelled();
            var viewModel = Create(18000m);
            viewModel.SelectCardCommand.Execute();

            viewModel.StartCardCommand.Execute();

            Assert.Empty(_closedWith);
            Assert.True(viewModel.HasError);
            Assert.False(viewModel.IsProcessing);
            Assert.Equal(1, _card.Requests);
        }
    }
}
