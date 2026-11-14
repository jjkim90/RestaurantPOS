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

        Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount);
    }

    public sealed record CardPaymentResult(bool IsSuccess, bool IsCancelled, string? PaymentKey, string? TransactionId, string? ErrorMessage)
    {
        public static CardPaymentResult Success(string paymentKey, string? transactionId) => new(true, false, paymentKey, transactionId, null);

        public static CardPaymentResult Cancelled() => new(false, true, null, null, null);

        public static CardPaymentResult Failed(string message) => new(false, false, null, null, message);
    }
}
