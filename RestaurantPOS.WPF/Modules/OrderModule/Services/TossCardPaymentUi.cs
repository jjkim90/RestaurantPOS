using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Modules.OrderModule.Views;
using Serilog;

namespace RestaurantPOS.WPF.Modules.OrderModule.Services
{
    /// <summary>
    /// 로컬 승인 서버의 토스 카드 결제창 페이지를 별도 창에 띄우고(WPF airspace 때문에 WebView2는 앱 안 오버레이에 둘 수 없다),
    /// 결제창이 성공하면 결제 시도를 저장한 뒤 승인한다.
    /// </summary>
    public sealed class TossCardPaymentUi : ICardPaymentUi
    {
        private readonly ITossPaymentsService _tossPaymentsService;

        private readonly IOrderService _orders;

        private readonly PaymentServerProcess _server;

        public TossCardPaymentUi(ITossPaymentsService tossPaymentsService, IOrderService orders, PaymentServerProcess server)
        {
            _orders = orders;
            _tossPaymentsService = tossPaymentsService;
            _server = server;
        }

        public bool IsAvailable => _tossPaymentsService.IsAvailable;

        public string UnavailableReason => "토스 테스트 결제는 토스 모드(로컬 승인 서버)에서만 쓸 수 있습니다.";

        public string ProviderName => "토스페이먼츠 결제창";

        public string Description => "결제창이 열리면 카드 정보를 입력해 결제를 마칩니다. 승인되면 이 창이 자동으로 닫힙니다.";

        public string ProcessingMessage => "토스 결제창을 여는 중입니다. 창이 열리면 결제를 진행하세요.";

        public bool IsDemo => false;

        public string? TestNotice => "토스 테스트 결제 · 실제 출금 없음";

        public const string ServerUnreachable = "로컬 승인 서버에 연결할 수 없습니다.";

        public async Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount)
        {
            if (!IsAvailable)
            {
                return CardPaymentResult.Failed(UnavailableReason);
            }

            // 승인 서버가 아직 뜨는 중이면 준비될 때까지(PaymentServerOptions.ReadyTimeout) 기다리고, 꺼져 있으면 다시 띄운다.
            // 연결할 수 없으면 이유만 알리고 데모 결제로 대체하지 않는다(다시 시도하거나 현금 결제).
            var serverProblem = await CheckServerAsync();
            if (serverProblem != null)
            {
                return CardPaymentResult.Failed(serverProblem);
            }

            var session = new CardApprovalSession();
            var window = new CardPaymentWindow(amount) { Owner = System.Windows.Application.Current.MainWindow };

            var requestId = $"{order.OrderNumber}-{Guid.NewGuid():N}";
            window.Closing += (_, e) => e.Cancel |= session.Approving;
            window.PaymentView.PaymentCompleted += async (_, e) =>
            {
                if (!session.Begin()) return;
                if (!e.IsSuccess)
                {
                    session.Finish(CardPaymentResult.Failed(e.ErrorMessage ?? "카드 결제에 실패했습니다."));
                    window.Close();
                    return;
                }

                try
                {
                    if (e.OrderId != requestId || e.Amount != amount || string.IsNullOrWhiteSpace(e.PaymentKey))
                        throw new InvalidOperationException("주문번호 또는 결제 금액이 일치하지 않습니다.");
                    await _orders.BeginCardApprovalAsync(order.OrderId, order.RetryOfTransactionId, requestId, e.PaymentKey, amount);
                    var response = await _tossPaymentsService.ConfirmPaymentAsync(e.PaymentKey, e.OrderId, e.Amount);
                    session.Finish(response.Status == "DONE" && response.OrderId == requestId && response.PaymentKey == e.PaymentKey && response.TotalAmount == amount
                        ? CardPaymentResult.Success(e.PaymentKey, response.LastTransactionKey)
                        : CardPaymentResult.Failed($"결제 승인 상태가 '{response.Status}'입니다."));
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "카드 결제 승인 실패 - OrderNumber: {OrderNumber}", order.OrderNumber);
                    session.Finish(CardPaymentResult.Failed(ex.Message));
                }

                if (window.IsVisible) window.Close();
            };
            window.PaymentView.PaymentCancelled += (_, _) =>
            {
                if (session.Approving) return;
                session.Dismiss(CardPaymentResult.Cancelled());
                window.Close();
            };
            window.Closed += (_, _) => session.Dismiss(CardPaymentResult.Cancelled());

            var orderName = string.IsNullOrWhiteSpace(order.TableName) ? $"주문 {order.OrderNumber}" : $"{order.TableName} 주문";
            var pageUrl = PaymentRedirect.PageUrl(_server.BaseAddress, requestId, amount, orderName);

            try
            {
                window.Show();
                await Task.Delay(100);
                await window.PaymentView.InitializePayment(pageUrl, _server.BaseAddress);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "카드 결제창 초기화 실패");
                session.Dismiss(CardPaymentResult.Failed($"결제창을 열지 못했습니다: {ex.Message}"));
                window.Close();
            }

            return await session.Result;
        }

        private async Task<string?> CheckServerAsync()
        {
            PaymentServerStatus status;
            try
            {
                status = await _server.EnsureReadyAsync();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "승인 서버 확인 실패");
                status = PaymentServerStatus.Failed(ex.Message);
            }

            if (status.IsReady)
                return null;

            Log.Warning("카드 결제 중단: 승인 서버 사용 불가 {Reason}", status.FailureReason);
            return $"{ServerUnreachable} {status.FailureReason}\n카드 결제 진행을 눌러 다시 시도하거나 현금으로 결제하세요.";
        }
    }
}
