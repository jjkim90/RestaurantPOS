using System;

namespace RestaurantPOS.Core.DTOs
{
    public class PaymentHistoryFilterDTO
    {
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? PaymentMethod { get; set; } // null=전체, "Cash"=현금, "Card"=카드
        public string? OrderStatus { get; set; } // null=전체, "Completed"=완료, "Cancelled"=취소
        public bool ShowOnlySyncErrors { get; set; } = false;
        public bool ShowOnlySyncFailed { get; set; } = false; // UI와 일치시키기 위한 별칭

        /// <summary>결제 전에 취소한 주문만 본다.</summary>
        public bool ShowOnlyVoided { get; set; }
        /// <summary>주문번호·테이블 이름의 일부, 또는 금액(숫자). 비어 있으면 검색하지 않는다.</summary>
        public string? SearchText { get; set; }

        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 50;

        /// <summary>건너뛸 행 수. 지정하면 PageNumber 대신 쓴다("더 보기"로 이어 붙일 때).</summary>
        public int? Offset { get; set; }
        
        // 기본값 설정
        public void SetDefaults()
        {
            if (!StartDate.HasValue)
                StartDate = DateTime.Today;
                
            if (!EndDate.HasValue)
                EndDate = DateTime.Today.AddDays(1).AddSeconds(-1); // 오늘 23:59:59
        }
    }
}