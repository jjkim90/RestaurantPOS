namespace RestaurantPOS.Core.DTOs
{
    /// <summary>조회 조건에 맞는 결제 내역 전체의 요약. 목록을 몇 건 불러왔는지와 무관하다.</summary>
    public class PaymentHistorySummaryDTO
    {
        /// <summary>조건에 맞는, 결제가 있었던 주문 수.</summary>
        public int OrderCount { get; set; }

        /// <summary>조건에 맞는, 결제 전에 취소한 주문 수. 결제 건수와 합계에는 들어가지 않는다.</summary>
        public int VoidedCount { get; set; }

        /// <summary>조건에 맞는 주문의 완료된 결제 합계.</summary>
        public decimal PaidTotal { get; set; }
    }
}
