using System;
using System.Collections.Generic;

namespace RestaurantPOS.Core.DTOs
{
    public class OrderDTO
    {
        public int OrderId { get; set; }
        public int? RetryOfTransactionId { get; set; }
        public int TableId { get; set; }
        public string TableName { get; set; } = string.Empty;
        public string OrderNumber { get; set; } = string.Empty;
        public DateTime OrderDate { get; set; }
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = "Pending";
        public string? PaymentMethod { get; set; }
        public DateTime? PaymentDate { get; set; }
        public string? PaymentKey { get; set; }  // 토스페이먼츠 결제 키
        public string? TransactionId { get; set; }  // 거래 ID
        public bool IsPrinted { get; set; }
        public List<OrderDetailDTO> OrderDetails { get; set; } = new List<OrderDetailDTO>();
        public List<PaymentTransactionDTO>? PaymentTransactions { get; set; }  // 복합 결제 정보
    }

    public class OrderDetailDTO
    {
        public int OrderDetailId { get; set; }
        public int OrderId { get; set; }
        public int MenuItemId { get; set; }
        public string MenuItemName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SubTotal { get; set; }
        public string? Note { get; set; }
        
        // 새로 추가된 속성들
        public bool IsNewItem { get; set; }  // 새로 추가된 항목인지 구분
        public string Status { get; set; } = "Pending";  // 항목 상태 (Pending, Confirmed, Cancelled)
        public DateTime? ConfirmedAt { get; set; }  // 주방 확정 시간
        public DateTime CreatedAt { get; set; }  // 생성 시간
    }

    public class OrderItemDTO
    {
        public int MenuItemId { get; set; }
        public string MenuItemName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SubTotal { get; set; }
    }
}