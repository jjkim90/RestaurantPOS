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

        Task<bool> PrintReceiptAsync(OrderDTO order);
        Task<bool> PrintKitchenOrderAsync(OrderDTO order, IEnumerable<OrderDetailDTO> newItems);
        Task<bool> ReprintReceiptAsync(OrderDTO order);
        Task<bool> PrintReceiptForPaymentHistoryAsync(PaymentHistoryDTO paymentHistory);
    }
}
