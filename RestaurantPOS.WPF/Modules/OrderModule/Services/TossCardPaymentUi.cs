using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.DTOs.TossPayments;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Modules.OrderModule.Views;
using Serilog;

namespace RestaurantPOS.WPF.Modules.OrderModule.Services
{
    /// <summary>
    /// Opens the TossPayments widget in a separate window (WebView2 cannot sit inside the in-app
    /// overlay because of WPF airspace) and approves the payment after the widget succeeds.
    /// </summary>
    public sealed class TossCardPaymentUi : ICardPaymentUi
    {
        private readonly ITossPaymentsService _tossPaymentsService;

        private readonly IOrderService _orders;

        public TossCardPaymentUi(ITossPaymentsService tossPaymentsService, IOrderService orders)
        {
            _orders = orders;
            _tossPaymentsService = tossPaymentsService;
        }

        public bool IsAvailable =>
            !string.IsNullOrWhiteSpace(_tossPaymentsService.GetClientKey()) &&
            !string.IsNullOrWhiteSpace(_tossPaymentsService.GetSecretKey());

        public string UnavailableReason =>
            "카드 결제를 쓰려면 appsettings.json의 TossPayments 테스트 키(ClientKey·SecretKey)가 필요합니다.";

        public string ProviderName => "토스페이먼츠 결제창";

        public string Description => "결제창이 열리면 카드 정보를 입력해 결제를 마칩니다. 승인되면 이 창이 자동으로 닫힙니다.";

        public string ProcessingMessage => "토스페이먼츠 결제창에서 결제를 진행하세요.";

        public bool IsDemo => false;

        public async Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount)
        {
            if (!IsAvailable)
            {
                return CardPaymentResult.Failed(UnavailableReason);
            }

            var completion = new TaskCompletionSource<CardPaymentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var window = new CardPaymentWindow(amount) { Owner = System.Windows.Application.Current.MainWindow };

            var requestId = $"{order.OrderNumber}-{Guid.NewGuid():N}";
            var approving = false;
            window.Closing += (_, e) => e.Cancel = approving;
            window.PaymentView.PaymentCompleted += async (_, e) =>
            {
                if (approving || completion.Task.IsCompleted) return;
                if (!e.IsSuccess)
                {
                    completion.TrySetResult(CardPaymentResult.Failed(e.ErrorMessage ?? "카드 결제에 실패했습니다."));
                    window.Close();
                    return;
                }

                try
                {
                    approving = true;
                    if (e.OrderId != requestId || e.Amount != amount || string.IsNullOrWhiteSpace(e.PaymentKey))
                        throw new InvalidOperationException("주문번호 또는 결제 금액이 일치하지 않습니다.");
                    await _orders.BeginCardApprovalAsync(order.OrderId, order.RetryOfTransactionId, requestId, e.PaymentKey, amount);
                    var response = await _tossPaymentsService.ConfirmPaymentAsync(e.PaymentKey, e.OrderId, e.Amount);
                    completion.TrySetResult(response.Status == "DONE" && response.OrderId == requestId && response.PaymentKey == e.PaymentKey && response.TotalAmount == amount
                        ? CardPaymentResult.Success(e.PaymentKey, response.LastTransactionKey)
                        : CardPaymentResult.Failed($"결제 승인 상태가 '{response.Status}'입니다."));
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "카드 결제 승인 실패 - OrderNumber: {OrderNumber}", order.OrderNumber);
                    completion.TrySetResult(CardPaymentResult.Failed(ex.Message));
                }

                approving = false;
                window.Close();
            };
            window.PaymentView.PaymentCancelled += (_, _) =>
            {
                if (approving) return;
                completion.TrySetResult(CardPaymentResult.Cancelled());
                window.Close();
            };
            window.Closed += (_, _) => completion.TrySetResult(CardPaymentResult.Cancelled());

            var request = new PaymentRequestDto
            {
                Method = "카드",
                Amount = (int)Math.Round(amount),
                OrderId = requestId,
                OrderName = $"{order.TableName} 주문",
                CustomerName = "매장고객",
                CustomerEmail = "customer@restaurant.com",
                CustomerMobilePhone = "01012345678",
                SuccessUrl = "restaurantpos://payment/success",
                FailUrl = "restaurantpos://payment/fail"
            };

            try
            {
                window.Show();
                await Task.Delay(100);
                await window.PaymentView.InitializePayment(request, _tossPaymentsService.GetClientKey());
            }
            catch (Exception ex)
            {
                Log.Error(ex, "카드 결제창 초기화 실패");
                completion.TrySetResult(CardPaymentResult.Failed($"결제창을 열지 못했습니다: {ex.Message}"));
                window.Close();
            }

            return await completion.Task;
        }
    }
}
