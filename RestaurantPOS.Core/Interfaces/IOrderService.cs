using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RestaurantPOS.Core.Interfaces
{
    public interface IOrderService
    {
        Task BeginCardApprovalAsync(int orderId, int? retryOf, string requestId, string paymentKey, decimal amount);
        Task<bool> RecoverCardApprovalAsync(int orderId);

        // 기존 메서드들
        Task<OrderDTO> CreateOrderAsync(int tableId, OrderItemDTO[] orderItems);
        Task<OrderDTO?> GetActiveOrderByTableIdAsync(int tableId);
        Task UpdateOrderStatusAsync(int orderId, string status);
        Task<OrderDTO> ProcessPaymentAsync(int orderId, string paymentMethod, string? paymentKey = null, string? transactionId = null);
        Task<string> GenerateOrderNumberAsync();
        
        // 새로운 메서드들
        Task<OrderDTO> GetOrCreateActiveOrderAsync(int tableId);  // 활성 주문 조회 또는 생성
        Task<OrderDTO> AddOrderItemsAsync(int orderId, IEnumerable<OrderItemDTO> orderItems);  // 기존 주문에 항목 추가
        Task<KitchenSendResult> SendToKitchenAsync(int tableId, int orderId, IReadOnlyCollection<OrderItemDTO> items);
        Task<KitchenSendResult> ConfirmPendingItemsAsync(int orderId);  // 대기 중인 항목만 주방으로 전송

        /// <summary>
        /// 주방으로 보낸 메뉴를 취소한다. 일부 수량만 취소하면 남은 수량의 행과 취소 행으로 나뉘고, 취소 행에는
        /// 사유가 남는다. 주문 합계는 취소분을 뺀 값으로 다시 계산하고 주방에는 취소 주문서를 보낸다.
        /// 결과의 SentItems는 이번에 취소한 항목이다.
        /// </summary>
        Task<KitchenSendResult> CancelOrderItemAsync(int orderDetailId, int quantity, string reason);

        /// <summary>
        /// 결제 전 주문을 통째로 취소한다. 남은 메뉴를 모두 취소로 바꾸고 주문을 닫고 테이블을 비우는 일을 한 번에
        /// 저장한다. 주방으로 이미 보낸 메뉴가 있으면 취소 주문서를 보낸다(결과의 SentItems).
        /// </summary>
        Task<KitchenSendResult> CancelOrderAsync(int orderId, string reason);

        /// <summary>
        /// 진행 중인 주문을 다른 테이블로 옮긴다. 주문의 테이블과 두 테이블의 상태를 한 번에 저장하고 주방에
        /// 알린다. 대상이 사용 중이면 <paramref name="allowMerge"/>가 true일 때만 그 테이블의 주문에 합친다(합석).
        /// false인데 사용 중이면 거부한다(빈 테이블을 골랐는데 그사이 다른 손님이 앉은 경우).
        /// </summary>
        Task<TableChangeResult> MoveOrderAsync(int orderId, int targetTableId, bool allowMerge = false);
        Task<OrderDTO> GetOrderWithDetailsAsync(int orderId);  // 상세 정보 포함한 주문 조회
        Task<IEnumerable<OrderDetailDTO>> GetPendingOrderDetailsAsync(int orderId);  // 대기 중인 주문 항목 조회
        Task<IEnumerable<OrderDetailDTO>> GetConfirmedOrderDetailsAsync(int orderId);  // 확정된 주문 항목 조회
        
        // 복합 결제 관련 메서드들
        Task<OrderDTO> ProcessMultiPaymentAsync(int orderId, List<(string paymentMethod, decimal amount, string? paymentKey, string? transactionId)> payments);
        Task<PaymentTransactionDTO> AddPaymentTransactionAsync(int orderId, string paymentMethod, decimal amount, string? paymentKey = null, string? transactionId = null);
        Task<List<PaymentTransactionDTO>> GetOrderPaymentTransactionsAsync(int orderId);
        Task<bool> HasCompletedPaymentsAsync(int orderId);
        
        // 결제 취소 관련 메서드
        Task<bool> CancelPaymentTransactionAsync(int paymentTransactionId, string reason);
        
        Task<bool> CanRetryPaymentAsync(int transactionId);

        // 재결제 관련 메서드
        Task<PaymentTransactionDTO> RetryPaymentAsync(int cancelledTransactionId, string newPaymentMethod, string? paymentKey = null, string? transactionId = null);
    }
}