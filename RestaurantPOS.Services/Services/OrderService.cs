using RestaurantPOS.Services.Mappings;
using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RestaurantPOS.Services
{
    public partial class OrderService : IOrderService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPrintService _printService;
        private readonly ITossPaymentsService? _tossPaymentsService;

        public OrderService(IUnitOfWork unitOfWork, IPrintService printService, ITossPaymentsService? tossPaymentsService = null)
        {
            _unitOfWork = unitOfWork;
            _printService = printService;
            _tossPaymentsService = tossPaymentsService;
        }

        public Task<OrderDTO> CreateOrderAsync(int tableId, OrderItemDTO[] orderItems) => RunAtomicAsync(async () =>
        {
            await _unitOfWork.LockOrderCreationAsync();
            var orderNumber = await _unitOfWork.ReserveOrderNumberAsync(DateTime.Now);
            
            var order = new Order
            {
                TableId = tableId,
                OrderNumber = orderNumber,
                OrderDate = DateTime.Now,
                TotalAmount = orderItems.Sum(x => x.SubTotal),
                Status = "Pending",
                IsPrinted = false,
                CreatedAt = DateTime.Now
            };

            // Order 생성
            await _unitOfWork.OrderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();

            // OrderDetail 생성
            foreach (var item in orderItems)
            {
                var orderDetail = new OrderDetail
                {
                    OrderId = order.OrderId,
                    MenuItemId = item.MenuItemId,
                    SoldItemName = string.IsNullOrWhiteSpace(item.MenuItemName)
                        ? (await _unitOfWork.MenuItemRepository.GetByIdAsync(item.MenuItemId))?.ItemName : item.MenuItemName,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    SubTotal = item.SubTotal,
                    CreatedAt = DateTime.Now
                };
                await _unitOfWork.OrderDetailRepository.AddAsync(orderDetail);
            }
            
            await _unitOfWork.SaveChangesAsync();

            // 생성된 주문 조회하여 반환
            var createdOrder = await _unitOfWork.OrderRepository.Query()
                .Include(o => o.Table)
                .Include(o => o.OrderDetails)
                .ThenInclude(od => od.MenuItem)
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(o => o.OrderId == order.OrderId)
                ?? throw new InvalidOperationException("생성한 주문을 찾을 수 없습니다.");

            return createdOrder.ToDto();
        });

        public async Task<OrderDTO?> GetActiveOrderByTableIdAsync(int tableId)
        {
            var order = await _unitOfWork.OrderRepository.Query()
                .Include(o => o.Table)
                .Include(o => o.OrderDetails)
                .ThenInclude(od => od.MenuItem)
                .IgnoreQueryFilters()
                .Where(o => o.TableId == tableId && (o.Status == "Pending" || o.Status == "InProgress"))
                .OrderByDescending(o => o.OrderDate)  // 가장 최근 주문을 가져오도록 정렬
                .FirstOrDefaultAsync();

            return order != null ? order.ToDto() : null;
        }

        public async Task UpdateOrderStatusAsync(int orderId, string status)
        {
            var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId);
            if (order != null)
            {
                order.Status = status;
                order.UpdatedAt = DateTime.Now;
                _unitOfWork.OrderRepository.Update(order);
                await _unitOfWork.SaveChangesAsync();
            }
        }

        public Task<OrderDTO> ProcessPaymentAsync(int orderId, string paymentMethod, string? paymentKey = null, string? transactionId = null) =>
            CompletePaymentAsync(orderId, paymentMethod, paymentKey, transactionId, DateTime.Now);

        private async Task<OrderDTO> CompletePaymentAsync(int orderId, string paymentMethod, string? paymentKey, string? transactionId, DateTime paidAt)
        {
            await _unitOfWork.BeginTransactionAsync();
            
            try
            {
                _unitOfWork.ClearChangeTracker();
                Log.Information("주문 결제 DB 반영 시작 - OrderId: {OrderId}, PaymentMethod: {PaymentMethod}",
                    orderId, paymentMethod);

                var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId);
                if (order == null)
                    throw new InvalidOperationException("주문을 찾을 수 없습니다.");

                if (paymentKey != null && await _unitOfWork.PaymentTransactionRepository.Query().AnyAsync(p =>
                    p.OrderId == orderId && p.PaymentKey == paymentKey && p.ReferenceTransactionId == null && p.Status == "Completed"))
                {
                    var recorded = await ReadPaidOrderAsync(orderId);
                    await _unitOfWork.CommitTransactionAsync();
                    return recorded;
                }
                var provider = await ConsumeApprovalAsync(orderId, null, paymentMethod, paymentKey, order.TotalAmount);
                EnsureOpen(order);

                // PaymentTransaction 생성
                var transaction = new PaymentTransaction
                {
                    OrderId = orderId,
                    PaymentMethod = paymentMethod,
                    Provider = provider,
                    Amount = order.TotalAmount,
                    PaymentKey = paymentKey,
                    TransactionId = transactionId,
                    Status = "Completed",
                    SyncStatus = "Synced",
                    PaymentDate = paidAt,
                    CreatedAt = DateTime.Now
                };
                
                await _unitOfWork.PaymentTransactionRepository.AddAsync(transaction);

                // Order 업데이트
                order.PaymentMethod = paymentMethod;
                order.PaymentDate = paidAt;
                order.PaymentKey = paymentKey;
                order.TransactionId = transactionId;
                order.Status = "Completed";
                order.UpdatedAt = DateTime.Now;
                
                _unitOfWork.OrderRepository.Update(order);

                // 테이블 상태도 변경
                var table = await _unitOfWork.TableRepository.GetByIdAsync(order.TableId);
                if (table != null)
                {
                    table.TableStatus = Core.Enums.TableStatus.Available;
                    table.UpdatedAt = DateTime.Now;
                    _unitOfWork.TableRepository.Update(table);
                }

                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();

                Log.Information("주문 결제 DB 반영 완료 - OrderId: {OrderId}", orderId);

                return await ReadPaidOrderAsync(orderId);
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                Log.Error(ex, "주문 결제 DB 반영 실패 - OrderId: {OrderId}, PaymentMethod: {PaymentMethod}",
                    orderId, paymentMethod);
                throw;
            }
        }

        private async Task<OrderDTO> ReadPaidOrderAsync(int orderId)
        {
            var order = await _unitOfWork.OrderRepository.Query().IgnoreQueryFilters().AsNoTracking()
                .Include(o => o.Table)
                .Include(o => o.OrderDetails).ThenInclude(d => d.MenuItem)
                .Include(o => o.PaymentTransactions)
                .SingleAsync(o => o.OrderId == orderId);
            return order.ToDto();
        }

        public Task<string> GenerateOrderNumberAsync() => RunAtomicAsync(async () =>
        {
            await _unitOfWork.LockOrderCreationAsync();
            return await _unitOfWork.ReserveOrderNumberAsync(DateTime.Now);
        });

        // 새로운 메서드 구현
        public Task<OrderDTO> GetOrCreateActiveOrderAsync(int tableId) => RunAtomicAsync(async () =>
        {
            await _unitOfWork.LockOrderCreationAsync();
            return await GetOrCreateInTransactionAsync(tableId);
        });

        private async Task<OrderDTO> GetOrCreateInTransactionAsync(int tableId)
        {
            // 기존 활성 주문 조회
            var activeOrder = await GetActiveOrderByTableIdAsync(tableId);
            if (activeOrder != null)
            {
                return activeOrder;
            }

            // 활성 주문이 없으면 새로 생성
            var orderNumber = await _unitOfWork.ReserveOrderNumberAsync(DateTime.Now);
            var order = new Order
            {
                TableId = tableId,
                OrderNumber = orderNumber,
                OrderDate = DateTime.Now,
                TotalAmount = 0,
                Status = "Pending",
                IsPrinted = false,
                CreatedAt = DateTime.Now
            };

            await _unitOfWork.OrderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();

            // 생성된 주문을 다시 조회하여 반환
            return await GetOrderWithDetailsAsync(order.OrderId);
        }

        public async Task<OrderDTO> AddOrderItemsAsync(int orderId, IEnumerable<OrderItemDTO> orderItems)
        {
            var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId);
            if (order == null)
                throw new InvalidOperationException("주문을 찾을 수 없습니다.");

            await EnsureNoApprovalAsync(orderId);
            foreach (var item in orderItems)
            {
                var orderDetail = new OrderDetail
                {
                    OrderId = orderId,
                    MenuItemId = item.MenuItemId,
                    SoldItemName = string.IsNullOrWhiteSpace(item.MenuItemName)
                        ? (await _unitOfWork.MenuItemRepository.GetByIdAsync(item.MenuItemId))?.ItemName : item.MenuItemName,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    SubTotal = item.SubTotal,
                    CreatedAt = DateTime.Now,
                    IsNewItem = true,  // 새로 추가되는 항목
                    Status = OrderDetailStatus.Pending  // 아직 주방에 전송되지 않음
                };
                await _unitOfWork.OrderDetailRepository.AddAsync(orderDetail);
            }

            // 주문 총액 업데이트
            var allDetails = await _unitOfWork.OrderDetailRepository
                .FindAsync(od => od.OrderId == orderId);
            order.TotalAmount = ActiveTotal(allDetails);
            order.UpdatedAt = DateTime.Now;
            _unitOfWork.OrderRepository.Update(order);

            await _unitOfWork.SaveChangesAsync();

            return await GetOrderWithDetailsAsync(orderId);
        }

        /// <summary>주문 합계에 들어가는 금액. 취소한 메뉴는 뺀다. 합계를 계산하는 곳은 모두 이 함수를 쓴다.</summary>
        private static decimal ActiveTotal(IEnumerable<OrderDetail> details) =>
            details.Where(d => d.Status != OrderDetailStatus.Cancelled).Sum(d => d.SubTotal);

        private static void EnsureOpen(Order order)
        {
            if (order.Status != "Pending" && order.Status != "InProgress")
            {
                throw new InvalidOperationException("결제가 끝났거나 취소된 주문은 바꿀 수 없습니다.");
            }
        }

        /// <summary>
        /// 여러 저장을 한 트랜잭션으로 묶는다. 실패하면 되돌린다(되돌릴 때 컨텍스트에 남은 수정 중 엔티티도
        /// UnitOfWork가 비우므로, 실패한 변경이 다음 저장에 섞여 들어가지 않는다).
        /// </summary>
        private async Task<T> RunAtomicAsync<T>(Func<Task<T>> work)
        {
            await _unitOfWork.BeginTransactionAsync();
            try
            {
                var result = await work();
                await _unitOfWork.CommitTransactionAsync();
                return result;
            }
            catch
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw;
            }
        }

        /// <summary>주방 출력은 저장을 되돌리지 않는다. 실패는 false로 돌려 화면이 알리게 한다.</summary>
        private static async Task<bool> TryPrintAsync(Func<Task<bool>> print, string what, int orderId)
        {
            try
            {
                return await print();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "{What} 출력 실패 - OrderId: {OrderId}", what, orderId);
                return false;
            }
        }

        public async Task<KitchenSendResult> CancelOrderItemAsync(int orderDetailId, int quantity, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("취소 사유를 골라 주세요.", nameof(reason));
            }

            reason = reason.Trim();
            var (orderId, cancelledId) = await RunAtomicAsync(async () =>
            {
                var detail = await _unitOfWork.OrderDetailRepository.GetByIdAsync(orderDetailId)
                    ?? throw new InvalidOperationException("취소할 메뉴를 찾을 수 없습니다.");
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(detail.OrderId)
                    ?? throw new InvalidOperationException("주문을 찾을 수 없습니다.");
                EnsureOpen(order);
                await EnsureNoApprovalAsync(order.OrderId);

                if (detail.Status != OrderDetailStatus.Confirmed)
                {
                    throw new InvalidOperationException("주방으로 보낸 메뉴만 취소할 수 있습니다.");
                }

                if (quantity < 1 || quantity > detail.Quantity)
                {
                    throw new ArgumentOutOfRangeException(nameof(quantity), $"취소할 수량은 1부터 {detail.Quantity}까지입니다.");
                }

                var now = DateTime.Now;
                OrderDetail cancelledRow;
                if (quantity == detail.Quantity)
                {
                    // 전량 취소: 행 자체를 취소로 바꾼다.
                    detail.Status = OrderDetailStatus.Cancelled;
                    detail.Note = reason;
                    _unitOfWork.OrderDetailRepository.Update(detail);
                    cancelledRow = detail;
                }
                else
                {
                    // 일부 취소: 남은 수량은 그대로 두고, 취소한 만큼을 사유와 함께 새 행으로 남긴다.
                    detail.Quantity -= quantity;
                    detail.SubTotal = detail.UnitPrice * detail.Quantity;
                    _unitOfWork.OrderDetailRepository.Update(detail);

                    cancelledRow = new OrderDetail
                    {
                        OrderId = detail.OrderId,
                        MenuItemId = detail.MenuItemId,
                        SoldItemName = detail.SoldItemName,
                        Quantity = quantity,
                        UnitPrice = detail.UnitPrice,
                        SubTotal = detail.UnitPrice * quantity,
                        Note = reason,
                        CreatedAt = now,
                        IsNewItem = false,
                        Status = OrderDetailStatus.Cancelled,
                        ConfirmedAt = detail.ConfirmedAt
                    };
                    await _unitOfWork.OrderDetailRepository.AddAsync(cancelledRow);
                }

                await _unitOfWork.SaveChangesAsync();

                var allDetails = await _unitOfWork.OrderDetailRepository.FindAsync(od => od.OrderId == order.OrderId);
                order.TotalAmount = ActiveTotal(allDetails);
                order.UpdatedAt = now;
                _unitOfWork.OrderRepository.Update(order);
                await _unitOfWork.SaveChangesAsync();

                return (order.OrderId, cancelledRow.OrderDetailId);
            });

            Log.Information("주문 메뉴 취소 - OrderId: {OrderId}, OrderDetailId: {OrderDetailId}, Quantity: {Quantity}, Reason: {Reason}",
                orderId, cancelledId, quantity, reason);

            var orderDto = await GetOrderWithDetailsAsync(orderId);
            var cancelledItems = orderDto.OrderDetails.Where(d => d.OrderDetailId == cancelledId).ToList();
            var printed = await TryPrintAsync(() => _printService.PrintKitchenCancelAsync(orderDto, cancelledItems, reason), "주방 취소 주문서", orderId);
            return new KitchenSendResult(orderDto, cancelledItems, printed);
        }

        public async Task<TableChangeResult> MoveOrderAsync(int orderId, int targetTableId, bool allowMerge = false)
        {
            var moved = await RunAtomicAsync(async () =>
            {
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId)
                    ?? throw new InvalidOperationException("주문을 찾을 수 없습니다.");
                EnsureOpen(order);
                await EnsureNoApprovalAsync(order.OrderId);
                if (order.TableId == targetTableId)
                {
                    throw new InvalidOperationException("지금 앉아 있는 테이블입니다. 다른 테이블을 골라 주세요.");
                }

                var source = await _unitOfWork.TableRepository.GetByIdAsync(order.TableId)
                    ?? throw new InvalidOperationException("원래 테이블을 찾을 수 없습니다.");
                var target = await _unitOfWork.TableRepository.GetByIdAsync(targetTableId)
                    ?? throw new InvalidOperationException("옮길 테이블을 찾을 수 없습니다.");
                var now = DateTime.Now;

                // 저장 직전의 상태로 다시 확인한다. 테이블을 고르는 사이에 다른 주문이 들어왔을 수 있다.
                if (target.TableStatus == TableStatus.Occupied)
                {
                    if (!allowMerge)
                    {
                        throw new InvalidOperationException($"{target.TableName}은(는) 이미 사용 중입니다. 다른 테이블을 고르거나 합석으로 다시 진행해 주세요.");
                    }

                    return await MergeIntoAsync(order, source, target, now);
                }

                if (target.TableStatus != TableStatus.Available)
                {
                    throw new InvalidOperationException($"{target.TableName}은(는) 지금 쓸 수 없는 상태입니다.");
                }

                order.TableId = target.TableId;
                order.UpdatedAt = now;
                _unitOfWork.OrderRepository.Update(order);

                target.TableStatus = TableStatus.Occupied;
                target.LastOrderTime = source.LastOrderTime;
                target.UpdatedAt = now;
                _unitOfWork.TableRepository.Update(target);

                source.TableStatus = TableStatus.Available;
                source.UpdatedAt = now;
                _unitOfWork.TableRepository.Update(source);

                await _unitOfWork.SaveChangesAsync();

                var details = await _unitOfWork.OrderDetailRepository.FindAsync(od => od.OrderId == order.OrderId);
                var activeIds = details.Where(d => d.Status != OrderDetailStatus.Cancelled).Select(d => d.OrderDetailId).ToList();
                return (OrderId: order.OrderId, MovedIds: activeIds, From: source.TableName, To: target.TableName, Merged: false);
            });

            Log.Information("테이블 {Kind} - OrderId: {OrderId} → {ResultOrderId}, {From} → {To}",
                moved.Merged ? "합석" : "이동", orderId, moved.OrderId, moved.From, moved.To);

            var orderDto = await GetOrderWithDetailsAsync(moved.OrderId);
            var movedItems = orderDto.OrderDetails.Where(d => moved.MovedIds.Contains(d.OrderDetailId)).ToList();
            var printed = await TryPrintAsync(
                () => _printService.PrintKitchenTableChangeAsync(orderDto, movedItems, moved.From, moved.To, moved.Merged),
                "주방 테이블 이동 주문서", moved.OrderId);
            return new TableChangeResult(orderDto, movedItems, moved.From, moved.To, moved.Merged, printed);
        }

        /// <summary>
        /// 합석: 원래 주문의 메뉴(취소 기록 포함)를 대상 테이블의 주문으로 모두 옮기고, 비게 된 원래 주문은 닫는다.
        /// 원래 주문에 메뉴가 하나도 남지 않으므로 결제 내역의 "주문 취소"에는 나오지 않는다.
        /// </summary>
        private async Task<(int OrderId, List<int> MovedIds, string From, string To, bool Merged)> MergeIntoAsync(
            Order order, Table source, Table target, DateTime now)
        {
            var targetOrder = await _unitOfWork.OrderRepository.Query()
                .Where(o => o.TableId == target.TableId && (o.Status == "Pending" || o.Status == "InProgress"))
                .OrderByDescending(o => o.OrderDate)
                .FirstOrDefaultAsync()
                ?? throw new InvalidOperationException($"{target.TableName}에서 진행 중인 주문을 찾을 수 없습니다.");

            var details = (await _unitOfWork.OrderDetailRepository.FindAsync(od => od.OrderId == order.OrderId)).ToList();
            var activeIds = details.Where(d => d.Status != OrderDetailStatus.Cancelled).Select(d => d.OrderDetailId).ToList();
            foreach (var detail in details)
            {
                detail.OrderId = targetOrder.OrderId;
                _unitOfWork.OrderDetailRepository.Update(detail);
            }

            await _unitOfWork.SaveChangesAsync();

            await EnsureNoApprovalAsync(targetOrder.OrderId);
            var merged = await _unitOfWork.OrderDetailRepository.FindAsync(od => od.OrderId == targetOrder.OrderId);
            targetOrder.TotalAmount = ActiveTotal(merged);
            targetOrder.UpdatedAt = now;
            _unitOfWork.OrderRepository.Update(targetOrder);

            order.Status = "Cancelled";
            order.TotalAmount = 0;
            order.UpdatedAt = now;
            _unitOfWork.OrderRepository.Update(order);

            source.TableStatus = TableStatus.Available;
            source.UpdatedAt = now;
            _unitOfWork.TableRepository.Update(source);

            await _unitOfWork.SaveChangesAsync();
            return (targetOrder.OrderId, activeIds, source.TableName, target.TableName, true);
        }

        public async Task<KitchenSendResult> CancelOrderAsync(int orderId, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("취소 사유를 골라 주세요.", nameof(reason));
            }

            reason = reason.Trim();
            var sentIds = await RunAtomicAsync(async () =>
            {
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId)
                    ?? throw new InvalidOperationException("주문을 찾을 수 없습니다.");
                EnsureOpen(order);
                await EnsureNoApprovalAsync(order.OrderId);

                var now = DateTime.Now;
                var details = (await _unitOfWork.OrderDetailRepository.FindAsync(od => od.OrderId == orderId)).ToList();

                // 주방이 이미 받은 메뉴만 취소 주문서에 찍는다(아직 보내지 않은 메뉴는 주방이 모른다).
                var sent = details.Where(d => d.Status == OrderDetailStatus.Confirmed).Select(d => d.OrderDetailId).ToList();
                foreach (var detail in details.Where(d => d.Status != OrderDetailStatus.Cancelled))
                {
                    detail.Status = OrderDetailStatus.Cancelled;
                    detail.Note = reason;
                    _unitOfWork.OrderDetailRepository.Update(detail);
                }

                order.Status = "Cancelled";
                order.TotalAmount = 0;
                order.UpdatedAt = now;   // 결제 시각이 없는 취소 주문은 이 시각이 결제 내역의 기준 시각이 된다
                _unitOfWork.OrderRepository.Update(order);

                var table = await _unitOfWork.TableRepository.GetByIdAsync(order.TableId);
                if (table != null && table.TableStatus == TableStatus.Occupied)
                {
                    table.TableStatus = TableStatus.Available;
                    table.UpdatedAt = now;
                    _unitOfWork.TableRepository.Update(table);
                }

                await _unitOfWork.SaveChangesAsync();
                return sent;
            });

            Log.Information("주문 취소 - OrderId: {OrderId}, Reason: {Reason}", orderId, reason);

            var orderDto = await GetOrderWithDetailsAsync(orderId);
            var cancelledItems = orderDto.OrderDetails.Where(d => sentIds.Contains(d.OrderDetailId)).ToList();
            var printed = cancelledItems.Count == 0
                || await TryPrintAsync(() => _printService.PrintKitchenCancelAsync(orderDto, cancelledItems, reason), "주방 취소 주문서", orderId);
            return new KitchenSendResult(orderDto, cancelledItems, printed);
        }

        public async Task<KitchenSendResult> SendToKitchenAsync(int tableId, int orderId, IReadOnlyCollection<OrderItemDTO> items)
        {
            if (items.Count == 0) throw new ArgumentException("전송할 메뉴가 없습니다.", nameof(items));
            var saved = await RunAtomicAsync(async () =>
            {
                await _unitOfWork.LockOrderCreationAsync();
                _unitOfWork.ClearChangeTracker();
                var table = await _unitOfWork.TableRepository.GetByIdAsync(tableId)
                    ?? throw new InvalidOperationException("테이블을 찾을 수 없습니다.");
                if (table.IsDeleted || table.TableStatus is not (TableStatus.Available or TableStatus.Occupied))
                    throw new InvalidOperationException("주문할 수 없는 테이블입니다.");
                var current = await GetOrCreateInTransactionAsync(tableId);
                if (orderId != 0 && orderId != current.OrderId)
                    throw new InvalidOperationException("테이블 주문이 변경되었습니다. 다시 열어 주세요.");
                await AddOrderItemsAsync(current.OrderId, items);
                if (table.TableStatus == TableStatus.Available)
                {
                    table.TableStatus = TableStatus.Occupied;
                    table.LastOrderTime = DateTime.Now;
                }
                return await ConfirmItemsInStoreAsync(current.OrderId);
            });
            return await PrintConfirmedAsync(saved.Order, saved.Items);
        }

        public async Task<KitchenSendResult> ConfirmPendingItemsAsync(int orderId)
        {
            var saved = await RunAtomicAsync(() => ConfirmItemsInStoreAsync(orderId));
            return await PrintConfirmedAsync(saved.Order, saved.Items);
        }

        private async Task<(OrderDTO Order, List<OrderDetailDTO> Items)> ConfirmItemsInStoreAsync(int orderId)
        {
            await EnsureNoApprovalAsync(orderId);
            // Pending 상태의 항목들을 먼저 조회 (주방 출력용)
            var pendingDetails = await _unitOfWork.OrderDetailRepository.Query()
                .Include(od => od.MenuItem)
                .IgnoreQueryFilters()
                .Where(od => od.OrderId == orderId && od.Status == OrderDetailStatus.Pending)
                .ToListAsync();

            // Pending 항목들을 DTO로 변환 (주방 출력용)
            var pendingItemDTOs = pendingDetails.Select(x => x.ToDto()).ToList();

            // 상태를 Confirmed로 변경
            foreach (var detail in pendingDetails)
            {
                detail.Status = OrderDetailStatus.Confirmed;
                detail.ConfirmedAt = DateTime.Now;
                detail.IsNewItem = false;  // 확정되면 더 이상 새 항목이 아님
                _unitOfWork.OrderDetailRepository.Update(detail);
            }

            // 주문의 IsPrinted 상태 업데이트 (주방 프린터로 출력되었다고 가정)
            var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId);
            if (order != null)
            {
                order.IsPrinted = true;
                order.UpdatedAt = DateTime.Now;
                
                // Order의 TotalAmount를 모든 OrderDetail의 합계로 재계산
                var allDetails = await _unitOfWork.OrderDetailRepository
                    .FindAsync(od => od.OrderId == orderId);
                order.TotalAmount = ActiveTotal(allDetails);
                
                _unitOfWork.OrderRepository.Update(order);
            }

            await _unitOfWork.SaveChangesAsync();

            return (await GetOrderWithDetailsAsync(orderId), pendingItemDTOs);
        }

        private async Task<KitchenSendResult> PrintConfirmedAsync(OrderDTO order, List<OrderDetailDTO> items)
        {
            var printed = items.Count == 0 || await TryPrintAsync(
                () => _printService.PrintKitchenOrderAsync(order, items), "주방 주문서", order.OrderId);
            return new KitchenSendResult(order, items, printed);
        }

        public async Task<OrderDTO> GetOrderWithDetailsAsync(int orderId)
        {
            var order = await _unitOfWork.OrderRepository.Query()
                .Include(o => o.Table)
                .Include(o => o.OrderDetails)
                .ThenInclude(od => od.MenuItem)
                .IgnoreQueryFilters() // 삭제된 메뉴 정보도 포함하여 과거 주문 조회 가능
                .FirstOrDefaultAsync(o => o.OrderId == orderId)
                ?? throw new InvalidOperationException($"주문 {orderId}을(를) 찾을 수 없습니다.");

            return order.ToDto();
        }

        public async Task<IEnumerable<OrderDetailDTO>> GetPendingOrderDetailsAsync(int orderId)
        {
            var pendingDetails = await _unitOfWork.OrderDetailRepository.Query()
                .Include(od => od.MenuItem)
                .Where(od => od.OrderId == orderId && od.Status == OrderDetailStatus.Pending)
                .ToListAsync();

            return pendingDetails.Select(x => x.ToDto()).ToList();
        }

        public async Task<IEnumerable<OrderDetailDTO>> GetConfirmedOrderDetailsAsync(int orderId)
        {
            var confirmedDetails = await _unitOfWork.OrderDetailRepository.Query()
                .Include(od => od.MenuItem)
                .Where(od => od.OrderId == orderId && od.Status == OrderDetailStatus.Confirmed)
                .ToListAsync();

            return confirmedDetails.Select(x => x.ToDto()).ToList();
        }

        // 복합 결제 관련 메서드들
        public async Task<OrderDTO> ProcessMultiPaymentAsync(int orderId, List<(string paymentMethod, decimal amount, string? paymentKey, string? transactionId)> payments)
        {
            await _unitOfWork.BeginTransactionAsync();
            
            try
            {
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId);
                if (order == null)
                    throw new InvalidOperationException($"주문 {orderId}을(를) 찾을 수 없습니다.");

                var totalPaidAmount = 0m;
                
                foreach (var payment in payments)
                {
                    var transaction = new PaymentTransaction
                    {
                        OrderId = orderId,
                        PaymentMethod = payment.paymentMethod,
                        Provider = PaymentTransaction.CardProvider(payment.paymentMethod, payment.paymentKey),
                        Amount = payment.amount,
                        PaymentKey = payment.paymentKey,
                        TransactionId = payment.transactionId,
                        Status = "Completed",
                        SyncStatus = "Synced",
                        PaymentDate = DateTime.Now,
                        CreatedAt = DateTime.Now
                    };
                    
                    await _unitOfWork.PaymentTransactionRepository.AddAsync(transaction);
                    totalPaidAmount += payment.amount;
                }

                // 주문 상태 업데이트
                if (totalPaidAmount >= order.TotalAmount)
                {
                    order.Status = "Completed";
                    order.PaymentDate = DateTime.Now;
                    order.PaymentMethod = "Multi"; // 복합 결제
                    
                    // 테이블 상태 업데이트
                    var table = await _unitOfWork.TableRepository.GetByIdAsync(order.TableId);
                    if (table != null)
                    {
                        table.TableStatus = TableStatus.Available;
                        table.UpdatedAt = DateTime.Now;
                    }
                }
                
                order.UpdatedAt = DateTime.Now;
                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();
                
                // 영수증 출력
                if (order.Status == "Completed")
                {
                    var orderDto = await GetOrderWithDetailsAsync(orderId);
                    await _printService.PrintReceiptAsync(orderDto);
                    return orderDto;
                }
                
                return await GetOrderWithDetailsAsync(orderId);
            }
            catch
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw;
            }
        }

        public async Task<PaymentTransactionDTO> AddPaymentTransactionAsync(int orderId, string paymentMethod, decimal amount, string? paymentKey = null, string? transactionId = null)
        {
            var transaction = new PaymentTransaction
            {
                OrderId = orderId,
                PaymentMethod = paymentMethod,
                Provider = PaymentTransaction.CardProvider(paymentMethod, paymentKey),
                Amount = amount,
                PaymentKey = paymentKey,
                TransactionId = transactionId,
                Status = "Completed",
                SyncStatus = "Synced",
                PaymentDate = DateTime.Now,
                CreatedAt = DateTime.Now
            };
            
            await _unitOfWork.PaymentTransactionRepository.AddAsync(transaction);
            await _unitOfWork.SaveChangesAsync();
            
            return transaction.ToDto();
        }

        public async Task<List<PaymentTransactionDTO>> GetOrderPaymentTransactionsAsync(int orderId)
        {
            var transactions = await _unitOfWork.PaymentTransactionRepository.Query()
                .Where(pt => pt.OrderId == orderId)
                .OrderBy(pt => pt.PaymentDate)
                .ToListAsync();
                
            return transactions.Select(x => x.ToDto()).ToList();
        }

        public async Task<bool> HasCompletedPaymentsAsync(int orderId)
        {
            return await _unitOfWork.PaymentTransactionRepository.Query()
                .AnyAsync(pt => pt.OrderId == orderId && pt.Status == "Completed");
        }

        public async Task<bool> CancelPaymentTransactionAsync(int paymentTransactionId, string reason)
        {
            await _unitOfWork.BeginTransactionAsync();
            
            try
            {
                var transaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(paymentTransactionId);
                if (transaction == null)
                    throw new InvalidOperationException($"결제 내역 {paymentTransactionId}을(를) 찾을 수 없습니다.");

                // 취소 가능 여부 확인
                if (transaction.Status != "Completed")
                    throw new InvalidOperationException("완료된 결제만 취소할 수 있습니다.");

                if (transaction.SyncStatus != "Synced")
                    throw new InvalidOperationException("동기화되지 않은 결제는 취소할 수 없습니다.");

                var provider = transaction.Provider ?? PaymentTransaction.CardProvider(transaction.PaymentMethod, transaction.PaymentKey);
                if (transaction.PaymentMethod == "Card" && provider != "Demo")
                {
                    if (provider != "Toss" || string.IsNullOrWhiteSpace(transaction.PaymentKey))
                        throw new InvalidOperationException("원거래의 토스 승인 정보를 확인하세요.");
                    if (_tossPaymentsService is not { IsAvailable: true })
                        throw new InvalidOperationException("토스 결제는 토스 모드(로컬 승인 서버)에서만 취소할 수 있습니다.");

                    var cancelResponse = await _tossPaymentsService.CancelPaymentAsync(transaction.PaymentKey, reason, transaction.Amount);
                    // API 응답이 성공이 아닌 경우 처리
                    if (cancelResponse.Status != "CANCELED")
                    {
                        throw new InvalidOperationException($"결제 취소 실패: {cancelResponse.Status}");
                    }
                }

                // DB 업데이트
                transaction.Status = "Cancelled";
                transaction.CancelledDate = DateTime.Now;
                transaction.CancelReason = reason;
                transaction.UpdatedAt = DateTime.Now;
                
                _unitOfWork.PaymentTransactionRepository.Update(transaction);

                // 해당 주문의 모든 결제가 취소되었는지 확인
                // (방금 취소한 건은 아직 저장 전이라 DB에는 완료로 남아 있으므로 빼고 센다)
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(transaction.OrderId)
                    ?? throw new InvalidOperationException($"주문 {transaction.OrderId}을(를) 찾을 수 없습니다.");
                var remainingPayments = await _unitOfWork.PaymentTransactionRepository.Query()
                    .Where(pt => pt.OrderId == transaction.OrderId && pt.Status == "Completed"
                                 && pt.PaymentTransactionId != paymentTransactionId)
                    .AnyAsync();

                if (!remainingPayments)
                {
                    // 모든 결제가 취소된 경우 주문 상태 업데이트
                    order.Status = "Cancelled";
                    order.UpdatedAt = DateTime.Now;
                    _unitOfWork.OrderRepository.Update(order);
                }

                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw new InvalidOperationException($"결제 취소 중 오류 발생: {ex.Message}", ex);
            }
        }

        public Task<bool> CanRetryPaymentAsync(int transactionId)
        {
            var payments = _unitOfWork.PaymentTransactionRepository.Query();
            return payments.AnyAsync(p => p.PaymentTransactionId == transactionId && p.Status == "Cancelled" &&
                p.SyncStatus == "Synced" && !payments.Any(r => r.ReferenceTransactionId == p.PaymentTransactionId));
        }

        public Task<PaymentTransactionDTO> RetryPaymentAsync(int cancelledTransactionId, string newPaymentMethod, string? paymentKey = null, string? transactionId = null) =>
            CompleteRetryAsync(cancelledTransactionId, newPaymentMethod, paymentKey, transactionId, DateTime.Now);

        private async Task<PaymentTransactionDTO> CompleteRetryAsync(int cancelledTransactionId, string newPaymentMethod, string? paymentKey, string? transactionId, DateTime paidAt)
        {
            await _unitOfWork.BeginTransactionAsync();
            
            try
            {
                _unitOfWork.ClearChangeTracker();
                if (paymentKey != null)
                {
                    var recorded = await _unitOfWork.PaymentTransactionRepository.Query().AsNoTracking().FirstOrDefaultAsync(p =>
                        p.ReferenceTransactionId == cancelledTransactionId && p.PaymentKey == paymentKey && p.Status == "Completed");
                    if (recorded != null)
                    {
                        await _unitOfWork.CommitTransactionAsync();
                        return recorded.ToDto();
                    }
                }
                // 취소된 트랜잭션 조회
                var cancelledTransaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(cancelledTransactionId);
                if (cancelledTransaction == null)
                    throw new InvalidOperationException($"결제 내역 {cancelledTransactionId}을(를) 찾을 수 없습니다.");

                // 취소된 결제인지 확인
                if (cancelledTransaction.Status != "Cancelled" || cancelledTransaction.SyncStatus != "Synced")
                    throw new InvalidOperationException("취소된 결제만 재결제할 수 있습니다.");

                var provider = await ConsumeApprovalAsync(cancelledTransaction.OrderId, cancelledTransactionId, newPaymentMethod, paymentKey, cancelledTransaction.Amount);
                // 이미 재결제된 건인지 확인
                var existingRetry = await _unitOfWork.PaymentTransactionRepository.Query()
                    .AnyAsync(pt => pt.ReferenceTransactionId == cancelledTransactionId && pt.SyncStatus != "Approving");
                
                if (existingRetry)
                    throw new InvalidOperationException("이미 재결제가 완료된 건입니다.");

                // 새로운 결제 트랜잭션 생성
                var newTransaction = new PaymentTransaction
                {
                    OrderId = cancelledTransaction.OrderId,
                    PaymentMethod = newPaymentMethod,
                    Provider = provider,
                    Amount = cancelledTransaction.Amount,
                    PaymentKey = paymentKey,
                    TransactionId = transactionId,
                    Status = "Completed",
                    SyncStatus = "Synced",
                    PaymentDate = paidAt,
                    ReferenceTransactionId = cancelledTransactionId, // 원래 취소 건 참조
                    CreatedAt = DateTime.Now
                };

                await _unitOfWork.PaymentTransactionRepository.AddAsync(newTransaction);

                // 주문 상태 확인 및 업데이트
                var order = await _unitOfWork.OrderRepository.GetByIdAsync(cancelledTransaction.OrderId)
                    ?? throw new InvalidOperationException($"주문 {cancelledTransaction.OrderId}을(를) 찾을 수 없습니다.");
                if (order.Status == "Cancelled")
                {
                    // 전체 취소된 주문이 재결제되면 다시 완료 상태로
                    order.Status = "Completed";
                    order.UpdatedAt = DateTime.Now;
                    _unitOfWork.OrderRepository.Update(order);
                }

                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();

                return newTransaction.ToDto();
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw new InvalidOperationException($"재결제 중 오류 발생: {ex.Message}", ex);
            }
        }
    }
}
