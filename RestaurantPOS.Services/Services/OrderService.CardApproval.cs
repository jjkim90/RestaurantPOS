using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.Entities;

namespace RestaurantPOS.Services;

public partial class OrderService
{
    private IQueryable<PaymentTransaction> PendingApprovals(int orderId) =>
        _unitOfWork.PaymentTransactionRepository.Query().Where(p =>
            p.OrderId == orderId && p.Provider == "Toss" && p.Status == "Pending" && p.SyncStatus == "Approving");

    private async Task EnsureNoApprovalAsync(int orderId)
    {
        if (await PendingApprovals(orderId).AnyAsync())
            throw new InvalidOperationException("확인 중인 카드 승인이 있습니다. 결제 화면에서 승인 결과를 다시 확인하세요.");
    }

    public Task BeginCardApprovalAsync(int orderId, int? retryOf, string requestId, string paymentKey, decimal amount) =>
        RunAtomicAsync(async () =>
        {
            await EnsureNoApprovalAsync(orderId);
            var order = await _unitOfWork.OrderRepository.GetByIdAsync(orderId, false)
                ?? throw new InvalidOperationException("주문을 찾을 수 없습니다.");
            if (retryOf.HasValue)
            {
                var payments = _unitOfWork.PaymentTransactionRepository.Query();
                if (!await payments.AnyAsync(p => p.OrderId == orderId && p.PaymentTransactionId == retryOf &&
                    p.Status == "Cancelled" && p.SyncStatus == "Synced" && p.Amount == amount) ||
                    await payments.AnyAsync(p => p.ReferenceTransactionId == retryOf))
                    throw new InvalidOperationException("재결제 가능한 거래인지 확인하세요.");
            }
            else
            {
                EnsureOpen(order);
                if (amount != order.TotalAmount)
                    throw new InvalidOperationException("주문 금액이 바뀌었습니다.");
            }
            await _unitOfWork.PaymentTransactionRepository.AddAsync(new PaymentTransaction
            {
                OrderId = orderId, ReferenceTransactionId = retryOf, Provider = "Toss", PaymentMethod = "Card",
                PaymentKey = paymentKey, TransactionId = requestId, Amount = amount, PaymentDate = DateTime.Now,
                Status = "Pending", SyncStatus = "Approving"
            });
            return await _unitOfWork.SaveChangesAsync();
        });

    // 승인 확인용 행은 실제 결제와 같은 트랜잭션에서 소비한다. 저장 실패 시 다음 조회에 남는다.
    private async Task<string?> ConsumeApprovalAsync(int orderId, int? retryOf, string method, string? key, decimal amount)
    {
        var pending = await PendingApprovals(orderId).SingleOrDefaultAsync();
        if (pending == null) return PaymentTransaction.CardProvider(method, key);
        if (method != "Card" || key != pending.PaymentKey || retryOf != pending.ReferenceTransactionId || amount != pending.Amount)
            throw new InvalidOperationException("먼저 진행 중인 카드 승인 결과를 확인하세요.");
        _unitOfWork.PaymentTransactionRepository.Remove(pending);
        return pending.Provider;
    }

    public async Task<bool> RecoverCardApprovalAsync(int orderId)
    {
        var pending = await PendingApprovals(orderId).AsNoTracking().SingleOrDefaultAsync();
        if (pending == null) return false;
        if (_tossPaymentsService is not { IsAvailable: true } || string.IsNullOrEmpty(pending.PaymentKey))
            throw new InvalidOperationException("기존 카드 승인을 조회할 수 없습니다. 토스 모드(로컬 승인 서버)에서 다시 확인하세요.");
        var result = await _tossPaymentsService.GetPaymentAsync(pending.PaymentKey);
        if (result.PaymentKey != pending.PaymentKey || result.OrderId != pending.TransactionId || result.TotalAmount != pending.Amount)
            throw new InvalidOperationException("승인 조회 결과와 저장된 결제 요청이 일치하지 않습니다.");
        if (result.Status is "ABORTED" or "EXPIRED" or "CANCELED")
        {
            await PendingApprovals(orderId).Where(p => p.PaymentTransactionId == pending.PaymentTransactionId).ExecuteDeleteAsync();
            return false;
        }
        if (result.Status != "DONE")
            throw new InvalidOperationException("카드 승인이 아직 확정되지 않았습니다. 잠시 뒤 다시 확인하세요.");
        var approvedAt = result.ApprovedAt ?? pending.PaymentDate;
        if (approvedAt.Kind == DateTimeKind.Utc) approvedAt = approvedAt.ToLocalTime();
        if (pending.ReferenceTransactionId is int original)
            await CompleteRetryAsync(original, "Card", pending.PaymentKey, result.LastTransactionKey, approvedAt);
        else
            await CompletePaymentAsync(orderId, "Card", pending.PaymentKey, result.LastTransactionKey, approvedAt);
        return true;
    }
}
