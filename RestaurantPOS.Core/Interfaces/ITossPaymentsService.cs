using RestaurantPOS.Core.DTOs.TossPayments;
using System.Threading.Tasks;

namespace RestaurantPOS.Core.Interfaces
{
    /// <summary>
    /// 카드 결제 승인·조회·취소. 토스 모드에서는 로컬 승인 서버가 토스를 대신 부르고, 앱은 토스 키를 갖지 않는다.
    /// </summary>
    public interface ITossPaymentsService
    {
        /// <summary>토스 원거래를 승인·조회·취소할 수 있으면 true(토스 모드의 승인 서버 클라이언트). 데모 결제 API는 false.</summary>
        bool IsAvailable { get; }

        Task<PaymentResponseDto> ConfirmPaymentAsync(string paymentKey, string orderId, decimal amount);
        Task<PaymentResponseDto> GetPaymentAsync(string paymentKey);
        Task<PaymentResponseDto> CancelPaymentAsync(string paymentKey, string cancelReason, decimal? cancelAmount = null);
    }
}
