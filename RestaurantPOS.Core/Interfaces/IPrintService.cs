using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RestaurantPOS.Core.Interfaces
{
    public interface IPrintService
    {
        /// <summary>출력 방식(프린터·미리보기·끄기). 실행 중에 바꿀 수 있다.</summary>
        PrintMode Mode { get; set; }

        /// <summary>영수증 머리에 찍는 매장 이름. 시스템 설정에서 바꾼다.</summary>
        string StoreName { get; set; }

        /// <summary>영수증 머리에 찍는 매장 전화번호. 비우면 찍지 않는다.</summary>
        string StorePhone { get; set; }

        Task<bool> PrintReceiptAsync(OrderDTO order);
        Task<bool> PrintKitchenOrderAsync(OrderDTO order, IEnumerable<OrderDetailDTO> newItems);

        /// <summary>주방에 "이 메뉴는 만들지 마세요"를 알리는 취소 주문서.</summary>
        Task<bool> PrintKitchenCancelAsync(OrderDTO order, IEnumerable<OrderDetailDTO> cancelledItems, string reason);

        /// <summary>주방에 "이 메뉴는 다른 테이블로 내 주세요"를 알리는 주문서(테이블 이동·합석).</summary>
        Task<bool> PrintKitchenTableChangeAsync(OrderDTO order, IEnumerable<OrderDetailDTO> movedItems, string fromTableName, string toTableName, bool merged);
        Task<bool> ReprintReceiptAsync(OrderDTO order);
        Task<bool> PrintReceiptForPaymentHistoryAsync(PaymentHistoryDTO paymentHistory);
    }
}
