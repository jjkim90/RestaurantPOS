namespace RestaurantPOS.Core.DTOs.TossPayments
{
    public class PaymentRequestDto
    {
        public string Method { get; set; } = "카드";
        public int Amount { get; set; }
        public string OrderId { get; set; } = string.Empty;
        public string OrderName { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string CustomerMobilePhone { get; set; } = string.Empty;
        public bool UseEscrow { get; set; } = false;
        public string SuccessUrl { get; set; } = string.Empty;
        public string FailUrl { get; set; } = string.Empty;
        public string WindowTarget { get; set; } = "iframe";
        public string FlowMode { get; set; } = "DEFAULT";
    }
}