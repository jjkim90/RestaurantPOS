using System;
using System.Collections.Generic;
using System.Linq;

namespace RestaurantPOS.Core.DTOs
{
    public class PaymentHistoryDTO
    {
        public int OrderId { get; set; }
        public string OrderNumber { get; set; } = string.Empty;
        public int TableId { get; set; }
        public string? TableName { get; set; }
        public DateTime OrderDate { get; set; }

        /// <summary>결제 시각. 결제 내역의 기간 필터·정렬·표시가 모두 이 값을 기준으로 한다.</summary>
        public DateTime? PaidAt { get; set; }

        /// <summary>결제 전에 주문을 취소한 시각. 결제가 있었던 주문은 null이다.</summary>
        public DateTime? VoidedAt { get; set; }

        /// <summary>결제하기 전에 통째로 취소한 주문인지(결제 기록이 없다).</summary>
        public bool IsVoided => OrderStatus == "Cancelled" && PaidAt == null;

        /// <summary>결제 내역에서 이 주문이 놓이는 시각: 결제 시각, 결제 전 취소면 취소 시각.</summary>
        public DateTime ClosedAt => PaidAt ?? VoidedAt ?? OrderDate;

        /// <summary>취소한 메뉴의 금액 합계. 결제 전 취소 주문에서는 취소 전 주문 금액이다.</summary>
        public decimal CancelledItemsAmount => OrderDetails
            .Where(d => d.Status == "Cancelled")
            .Sum(d => d.SubTotal);

        public bool HasPayments => PaymentTransactions.Count > 0;
        public decimal TotalAmount { get; set; }
        public string OrderStatus { get; set; } = string.Empty;
        
        // 주문 상세
        public List<OrderDetailDTO> OrderDetails { get; set; } = new List<OrderDetailDTO>();
        
        // 결제 트랜잭션
        public List<PaymentTransactionDTO> PaymentTransactions { get; set; } = new List<PaymentTransactionDTO>();
        
        // 계산된 속성
        public decimal PaidAmount => PaymentTransactions
            .Where(pt => pt.Status == "Completed")
            .Sum(pt => pt.Amount);
            
        public decimal CancelledAmount => PaymentTransactions
            .Where(pt => pt.Status == "Cancelled")
            .Sum(pt => pt.Amount);
            
        public bool HasSyncError => PaymentTransactions
            .Any(pt => pt.SyncStatus == "Failed");
            
        public string Status => OrderStatus switch
        {
            "Pending" => "대기중",
            "Confirmed" => "확정됨",
            "Completed" => "완료",
            "Cancelled" => "취소됨",
            _ => OrderStatus
        };
        
        public string PaymentMethodsSummary => string.Join(", ", 
            PaymentTransactions
                .Where(pt => pt.Status == "Completed")
                .GroupBy(pt => pt.DisplayPaymentMethod)
                .Select(g => $"{g.Key}: {g.Sum(pt => pt.Amount):N0}원"));
    }
}