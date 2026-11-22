using RestaurantPOS.Services.Mappings;
using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RestaurantPOS.Services.Services
{
    public class PaymentHistoryService : IPaymentHistoryService
    {
        private readonly IUnitOfWork _unitOfWork;

        public PaymentHistoryService(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<(List<PaymentHistoryDTO> Items, int TotalCount)> GetPaymentHistoryAsync(PaymentHistoryFilterDTO filter)
        {
            var query = BuildFilteredQuery(filter);

            // 총 개수
            var totalCount = await query.CountAsync();

            // 페이징. 결제 시각이 같은 주문의 순서가 쪽마다 달라지지 않게 주문 ID로 한 번 더 정렬한다.
            var items = await query.IgnoreQueryFilters()
                .Include(o => o.OrderDetails)
                    .ThenInclude(od => od.MenuItem)
                .Include(o => o.PaymentTransactions)
                .Include(o => o.Table)
                .OrderByDescending(o => o.PaymentDate ?? o.UpdatedAt)
                .ThenByDescending(o => o.OrderId)
                .Skip(filter.Offset ?? (filter.PageNumber - 1) * filter.PageSize)
                .Take(filter.PageSize)
                .ToListAsync();

            var dtos = items.Select(MapToPaymentHistoryDTO).ToList();

            return (dtos, totalCount);
        }

        public async Task<PaymentHistorySummaryDTO> GetPaymentHistorySummaryAsync(PaymentHistoryFilterDTO filter)
        {
            var query = BuildFilteredQuery(filter);

            // 결제 전에 취소한 주문은 결제 건수와 합계에 넣지 않고 따로 센다.
            var orderCount = await query.CountAsync(o => o.PaymentDate != null);
            var voidedCount = await query.CountAsync(o => o.PaymentDate == null);
            var paidTotal = await query
                .SelectMany(o => o.PaymentTransactions)
                .Where(pt => pt.Status == "Completed")
                .SumAsync(pt => pt.Amount);

            return new PaymentHistorySummaryDTO { OrderCount = orderCount, VoidedCount = voidedCount, PaidTotal = paidTotal };
        }

        /// <summary>목록과 요약이 같은 조건을 쓰도록 필터를 한곳에서 만든다.</summary>
        private IQueryable<Order> BuildFilteredQuery(PaymentHistoryFilterDTO filter)
        {
            filter.SetDefaults();

            // 읽기 전용 조회라 추적하지 않는다. 다른 컨텍스트가 방금 바꾼 결제 상태도 그대로 읽힌다.
            var query = _unitOfWork.OrderRepository.Query()
                .AsNoTracking()
                .Where(o => o.Status == "Completed" || o.Status == "Cancelled")
                // 결제 기록이 없는 주문은 "결제 전에 취소한 주문"(취소한 메뉴가 남아 있는 주문)만 보여 준다.
                // 합석으로 비워진 주문은 메뉴가 모두 옮겨 가서 여기에 걸리지 않는다.
                .Where(o => o.PaymentDate != null || o.OrderDetails.Any(d => d.Status == OrderDetailStatus.Cancelled));

            // 날짜 필터: 결제 시각 기준. 결제 전에 취소한 주문은 취소 시각(마지막 수정 시각)을 쓴다.
            if (filter.StartDate.HasValue)
                query = query.Where(o => (o.PaymentDate ?? o.UpdatedAt) >= filter.StartDate.Value);

            if (filter.EndDate.HasValue)
                query = query.Where(o => (o.PaymentDate ?? o.UpdatedAt) <= filter.EndDate.Value);

            if (filter.ShowOnlyVoided)
                query = query.Where(o => o.PaymentDate == null);

            // 주문 상태 필터
            if (!string.IsNullOrEmpty(filter.OrderStatus))
                query = query.Where(o => o.Status == filter.OrderStatus);

            // 결제 수단 필터 - UI에서 "현금"/"카드"를 DB의 "Cash"/"Card"로 매핑
            if (!string.IsNullOrEmpty(filter.PaymentMethod))
            {
                var paymentMethod = filter.PaymentMethod switch
                {
                    "현금" => "Cash",
                    "카드" => "Card",
                    _ => filter.PaymentMethod
                };
                query = query.Where(o => o.PaymentTransactions.Any(pt => 
                    pt.PaymentMethod == paymentMethod && pt.Status == "Completed"));
            }

            // 동기화 오류 필터
            if (filter.ShowOnlySyncErrors || filter.ShowOnlySyncFailed)
                query = query.Where(o => o.PaymentTransactions.Any(pt => pt.SyncStatus == "Failed"));

            // 검색: 주문번호나 테이블 이름의 일부, 숫자만 넣으면 주문 금액·결제 금액과도 맞춰 본다.
            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var text = filter.SearchText.Trim();
                var isAmount = TryParseAmount(text, out var amount);
                query = query.Where(o =>
                    o.OrderNumber.Contains(text) ||
                    o.Table.TableName.Contains(text) ||
                    (isAmount && (o.TotalAmount == amount || o.PaymentTransactions.Any(pt => pt.Amount == amount))));
            }

            return query;
        }

        /// <summary>"36,000", "36000원"처럼 숫자와 자릿수 기호·'원'만 있으면 금액으로 본다.</summary>
        private static bool TryParseAmount(string text, out decimal amount)
        {
            amount = 0;
            if (text.Any(c => !char.IsDigit(c) && c != ',' && c != '원' && c != ' '))
            {
                return false;
            }

            var digits = new string(text.Where(char.IsDigit).ToArray());
            return digits.Length is > 0 and <= 12 && decimal.TryParse(digits, out amount);
        }

        public async Task<PaymentHistoryDTO?> GetPaymentHistoryDetailAsync(int orderId)
        {
            var order = await _unitOfWork.OrderRepository.Query().IgnoreQueryFilters().AsNoTracking()
                .Include(o => o.OrderDetails)
                    .ThenInclude(od => od.MenuItem)
                .Include(o => o.PaymentTransactions)
                .Include(o => o.Table)
                .FirstOrDefaultAsync(o => o.OrderId == orderId);

            return order != null ? MapToPaymentHistoryDTO(order) : null;
        }

        public async Task<PaymentTransactionDTO> MarkPaymentAsCancelPendingAsync(int paymentTransactionId)
        {
            var transaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(paymentTransactionId);
            if (transaction == null)
                throw new InvalidOperationException($"결제 트랜잭션 {paymentTransactionId}을(를) 찾을 수 없습니다.");

            transaction.Status = "Pending";
            transaction.SyncStatus = "Pending";
            transaction.UpdatedAt = DateTime.Now;

            await _unitOfWork.SaveChangesAsync();

            return transaction.ToDto();
        }

        public async Task<PaymentTransactionDTO> ConfirmCancellationAsync(int paymentTransactionId, PaymentCancelResultDTO result)
        {
            var transaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(paymentTransactionId);
            if (transaction == null)
                throw new InvalidOperationException($"결제 트랜잭션 {paymentTransactionId}을(를) 찾을 수 없습니다.");

            if (result.IsSuccess)
            {
                transaction.Status = "Cancelled";
                transaction.SyncStatus = "Synced";
                transaction.CancelledDate = result.CancelledAt;
                transaction.CancelReason = result.CancelReason;
            }
            else
            {
                transaction.Status = "Completed"; // 취소 실패 시 원상태로
                transaction.SyncStatus = result.CanRetry ? "Failed" : "Synced";
            }

            transaction.UpdatedAt = DateTime.Now;
            await _unitOfWork.SaveChangesAsync();

            return transaction.ToDto();
        }

        public async Task<PaymentTransactionDTO> MarkCancellationFailedAsync(int paymentTransactionId, string errorMessage)
        {
            var transaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(paymentTransactionId);
            if (transaction == null)
                throw new InvalidOperationException($"결제 트랜잭션 {paymentTransactionId}을(를) 찾을 수 없습니다.");

            transaction.Status = "Completed"; // 취소 실패 시 원상태로
            transaction.SyncStatus = "Failed";
            transaction.CancelReason = $"취소 실패: {errorMessage}";
            transaction.UpdatedAt = DateTime.Now;

            await _unitOfWork.SaveChangesAsync();

            return transaction.ToDto();
        }

        public async Task<List<PaymentTransactionDTO>> GetFailedSyncTransactionsAsync()
        {
            var failedTransactions = await _unitOfWork.PaymentTransactionRepository.Query()
                .Where(pt => pt.SyncStatus == "Failed")
                .OrderBy(pt => pt.UpdatedAt)
                .Take(10) // 한 번에 10개씩 처리
                .ToListAsync();

            return failedTransactions.Select(x => x.ToDto()).ToList();
        }

        public async Task<PaymentTransactionDTO> UpdateSyncStatusAsync(int paymentTransactionId, string syncStatus)
        {
            var transaction = await _unitOfWork.PaymentTransactionRepository.GetByIdAsync(paymentTransactionId);
            if (transaction == null)
                throw new InvalidOperationException($"결제 트랜잭션 {paymentTransactionId}을(를) 찾을 수 없습니다.");

            transaction.SyncStatus = syncStatus;
            transaction.UpdatedAt = DateTime.Now;

            await _unitOfWork.SaveChangesAsync();

            return transaction.ToDto();
        }

        public async Task<decimal> GetTotalSalesAsync(PaymentHistoryFilterDTO filter)
        {
            filter.SetDefaults();

            var query = _unitOfWork.PaymentTransactionRepository.Query()
                .Where(pt => pt.Status == "Completed");

            if (filter.StartDate.HasValue)
                query = query.Where(pt => pt.PaymentDate >= filter.StartDate.Value);
            
            if (filter.EndDate.HasValue)
                query = query.Where(pt => pt.PaymentDate <= filter.EndDate.Value);

            if (!string.IsNullOrEmpty(filter.PaymentMethod))
                query = query.Where(pt => pt.PaymentMethod == filter.PaymentMethod);

            return await query.SumAsync(pt => pt.Amount);
        }

        public async Task<Dictionary<string, decimal>> GetSalesByPaymentMethodAsync(PaymentHistoryFilterDTO filter)
        {
            filter.SetDefaults();

            var query = _unitOfWork.PaymentTransactionRepository.Query()
                .Where(pt => pt.Status == "Completed");

            if (filter.StartDate.HasValue)
                query = query.Where(pt => pt.PaymentDate >= filter.StartDate.Value);
            
            if (filter.EndDate.HasValue)
                query = query.Where(pt => pt.PaymentDate <= filter.EndDate.Value);

            var result = await query
                .GroupBy(pt => pt.PaymentMethod)
                .Select(g => new { Method = g.Key, Total = g.Sum(pt => pt.Amount) })
                .ToDictionaryAsync(x => x.Method, x => x.Total);

            return result;
        }

        public async Task<int> GetTransactionCountAsync(PaymentHistoryFilterDTO filter)
        {
            filter.SetDefaults();

            var query = _unitOfWork.OrderRepository.Query()
                .Where(o => o.Status == "Completed");

            if (filter.StartDate.HasValue)
                query = query.Where(o => o.PaymentDate >= filter.StartDate.Value);
            
            if (filter.EndDate.HasValue)
                query = query.Where(o => o.PaymentDate <= filter.EndDate.Value);

            return await query.CountAsync();
        }

        private PaymentHistoryDTO MapToPaymentHistoryDTO(Order order)
        {
            var dto = new PaymentHistoryDTO
            {
                OrderId = order.OrderId,
                OrderNumber = order.OrderNumber,
                TableId = order.TableId,
                TableName = order.Table?.TableName,
                OrderDate = order.OrderDate,
                PaidAt = order.PaymentDate,
                VoidedAt = order.PaymentDate == null && order.Status == "Cancelled" ? order.UpdatedAt : null,
                TotalAmount = order.TotalAmount,
                OrderStatus = order.Status,
                OrderDetails = order.OrderDetails.Select(x => x.ToDto()).ToList(),
                PaymentTransactions = order.PaymentTransactions.Select(x => x.ToDto()).ToList()
            };

            var replaced = dto.PaymentTransactions.Where(p => p.ReferenceTransactionId.HasValue && p.SyncStatus != "Approving")
                .Select(p => p.ReferenceTransactionId!.Value).ToHashSet();
            foreach (var payment in dto.PaymentTransactions)
                payment.HasReplacement = replaced.Contains(payment.PaymentTransactionId);
            return dto;
        }
    }
}