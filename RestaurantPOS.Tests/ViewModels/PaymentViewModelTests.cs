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
        public void 빠른_금액은_지폐_단위로_더하고_지우기를_누르면_처음부터_다시_넣는다()
        {
            var viewModel = new PaymentViewModel(new FakeCardPaymentUi())
            {
                Order = new RestaurantPOS.Core.DTOs.OrderDTO { OrderNumber = "20260101-001", TableName = "테이블1", TotalAmount = 23000m }
            };

            // 처음에는 결제 금액이 채워져 있고, 빠른 금액을 누르면 그 값부터 새로 쌓는다.
            viewModel.AddAmountCommand.Execute("10000");
            viewModel.AddAmountCommand.Execute("10000");
            viewModel.AddAmountCommand.Execute("5000");
            Assert.Equal(25000m, viewModel.ReceivedAmount);
            Assert.Equal(2000m, viewModel.ChangeAmount);

            viewModel.AddAmountCommand.Execute("1000");
            Assert.Equal(26000m, viewModel.ReceivedAmount);

            viewModel.ClearCommand.Execute();
            Assert.Equal(0m, viewModel.ReceivedAmount);
            Assert.True(viewModel.IsShort);
            Assert.False(viewModel.CompleteCashCommand.CanExecute());

            viewModel.AddAmountCommand.Execute("50000");
            Assert.Equal(50000m, viewModel.ReceivedAmount);
            Assert.Equal(27000m, viewModel.ChangeAmount);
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

        [Fact]
        public void 승인_서버에_연결하지_못하면_이유를_보여_주고_다시_시도나_현금_결제만_남긴다()
        {
            const string reason = "로컬 승인 서버에 연결할 수 없습니다. 승인 서버가 종료됐습니다(종료 코드 1).";
            _card.Result = CardPaymentResult.Failed(reason);
            var viewModel = Create(18000m);
            viewModel.SelectCardCommand.Execute();

            viewModel.StartCardCommand.Execute();

            Assert.Empty(_closedWith);
            Assert.Equal(reason, viewModel.ErrorMessage);
            Assert.True(viewModel.StartCardCommand.CanExecute());
            viewModel.StartCardCommand.Execute();
            Assert.Equal(2, _card.Requests);

            viewModel.SelectCashCommand.Execute();
            viewModel.CompleteCashCommand.Execute();
            Assert.Equal("Cash", Assert.IsType<PaymentOutcome>(Assert.Single(_closedWith)).Method);
        }

        [Fact]
        public void 테스트_결제_표시는_결제_수단이_알려_줄_때만_보인다()
        {
            var demo = Create(18000m);
            Assert.True(demo.CardIsDemo);
            Assert.False(demo.HasCardTestNotice);

            _card.TestNotice = "토스 테스트 결제 · 실제 출금 없음";
            var test = Create(18000m);
            Assert.True(test.HasCardTestNotice);
            Assert.Equal("토스 테스트 결제 · 실제 출금 없음", test.CardTestNotice);
        }
    }
}
