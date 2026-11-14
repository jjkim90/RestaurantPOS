using RestaurantPOS.Core.DTOs.TossPayments;
using RestaurantPOS.Core.Interfaces;

namespace RestaurantPOS.Services.Services
{
    /// <summary>
    /// 토스페이먼츠 키가 없을 때 쓰는 데모 결제 API. 네트워크를 쓰지 않고 승인과 취소를 바로 성공으로 돌려준다.
    /// 결제 키는 "demo_"로 시작해서 실제 결제와 구분된다.
    /// </summary>
    public sealed class FakeTossPaymentsService : ITossPaymentsService
    {
        public const string KeyPrefix = "demo_";

        public static string NewPaymentKey() => $"{KeyPrefix}pay_{Guid.NewGuid():N}";

        public Task<PaymentResponseDto> ConfirmPaymentAsync(string paymentKey, string orderId, decimal amount)
        {
            return Task.FromResult(CreateResponse(paymentKey, orderId, amount, "DONE"));
        }

        public Task<PaymentResponseDto> GetPaymentAsync(string paymentKey)
        {
            return Task.FromResult(CreateResponse(paymentKey, string.Empty, 0, "DONE"));
        }

        public Task<PaymentResponseDto> CancelPaymentAsync(string paymentKey, string cancelReason, decimal? cancelAmount = null)
        {
            var response = CreateResponse(paymentKey, string.Empty, cancelAmount ?? 0, "CANCELED");
            response.BalanceAmount = 0;
            return Task.FromResult(response);
        }

        public string GetClientKey() => string.Empty;

        public string GetSecretKey() => string.Empty;

        public bool IsTestMode() => true;

        private static PaymentResponseDto CreateResponse(string paymentKey, string orderId, decimal amount, string status)
        {
            var now = DateTime.Now;
            return new PaymentResponseDto
            {
                PaymentKey = paymentKey,
                OrderId = orderId,
                Type = "NORMAL",
                Method = "카드",
                Currency = "KRW",
                Status = status,
                TotalAmount = amount,
                BalanceAmount = amount,
                RequestedAt = now,
                ApprovedAt = now,
                LastTransactionKey = $"{KeyPrefix}tx_{Guid.NewGuid():N}"
            };
        }
    }
}
