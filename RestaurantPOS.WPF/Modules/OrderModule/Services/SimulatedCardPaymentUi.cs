using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.Services.Services;
using RestaurantPOS.WPF.Infrastructure.Payments;
using Serilog;

namespace RestaurantPOS.WPF.Modules.OrderModule.Services
{
    /// <summary>
    /// 결제 키가 없을 때의 카드 결제. 결제창 없이 단말기 승인을 흉내 내고, 승인 요청은 데모 결제 API로 보낸다.
    /// 결제 오버레이 안에서 진행 상태만 보여 주므로 별도 창이 뜨지 않는다.
    /// </summary>
    public sealed class SimulatedCardPaymentUi : ICardPaymentUi
    {
        private static readonly TimeSpan ApprovalDelay = TimeSpan.FromSeconds(1.5);

        private readonly ITossPaymentsService _payments;

        public SimulatedCardPaymentUi(FakeTossPaymentsService payments)
        {
            _payments = payments;
        }

        public bool IsAvailable => true;

        public bool IsDemo => true;

        public string? TestNotice => null;

        public string UnavailableReason => string.Empty;

        public string ProviderName => "데모 결제";

        public string Description =>
            "실제 승인 없이 카드 결제 과정을 시연합니다. 진행하면 잠시 뒤 승인됩니다.";

        public string ProcessingMessage => "카드 승인 중입니다…";

        public async Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount)
        {
            await Task.Delay(ApprovalDelay);

            var paymentKey = FakeTossPaymentsService.NewPaymentKey();
            var response = await _payments.ConfirmPaymentAsync(paymentKey, order.OrderNumber, amount);
            if (response.Status != "DONE")
            {
                return CardPaymentResult.Failed($"결제 승인 상태가 '{response.Status}'입니다.");
            }

            Log.Information("데모 카드 결제 승인 - OrderNumber: {OrderNumber}, Amount: {Amount}", order.OrderNumber, amount);
            return CardPaymentResult.Success(paymentKey, response.LastTransactionKey);
        }
    }
}
