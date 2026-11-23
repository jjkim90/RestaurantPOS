using RestaurantPOS.Core.DTOs;

namespace RestaurantPOS.WPF.Infrastructure.Payments
{
    /// <summary>
    /// Card payment interaction (payment window plus approval). The order screen and the payment
    /// history retry flow depend on this abstraction, not on a specific gateway UI.
    /// </summary>
    public interface ICardPaymentUi
    {
        /// <summary>False when the gateway cannot be used (e.g. missing keys).</summary>
        bool IsAvailable { get; }

        /// <summary>Why card payment is unavailable, shown to staff.</summary>
        string UnavailableReason { get; }

        /// <summary>Short label for the flow, e.g. "토스페이먼츠 결제창".</summary>
        string ProviderName { get; }

        /// <summary>결제 수단 안내 문구(결제 오버레이의 카드 영역).</summary>
        string Description { get; }

        /// <summary>승인을 기다리는 동안 보여 줄 문구.</summary>
        string ProcessingMessage { get; }

        /// <summary>실제 승인 없이 시연하는 데모 결제인지 여부. 화면에 "데모 결제" 표시를 붙인다.</summary>
        bool IsDemo { get; }

        /// <summary>
        /// 결제창은 실제와 같지만 돈이 나가지 않는 테스트 결제임을 알리는 문구(예: "토스 테스트 결제 · 실제 출금 없음").
        /// 데모 결제(<see cref="IsDemo"/>)와 따로 표시한다. 해당하지 않으면 null.
        /// </summary>
        string? TestNotice { get; }

        Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount);
    }

    public sealed record CardPaymentResult(bool IsSuccess, bool IsCancelled, string? PaymentKey, string? TransactionId, string? ErrorMessage)
    {
        public static CardPaymentResult Success(string paymentKey, string? transactionId) => new(true, false, paymentKey, transactionId, null);

        public static CardPaymentResult Cancelled() => new(false, true, null, null, null);

        public static CardPaymentResult Failed(string message) => new(false, false, null, null, message);
    }
}
