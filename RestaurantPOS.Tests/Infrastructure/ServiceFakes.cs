using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;

namespace RestaurantPOS.Tests.Infrastructure
{
    /// <summary>출력 요청을 기록만 하는 대역. 주방 주문서에 어떤 메뉴가 갔는지 확인할 때 쓴다.</summary>
    public sealed class RecordingPrintService : IPrintService
    {
        public PrintMode Mode { get; set; } = PrintMode.Preview;

        public string StoreName { get; set; } = "맛있는 식당";

        public string StorePhone { get; set; } = "02-1234-5678";

        public List<(OrderDTO Order, List<OrderDetailDTO> Items)> KitchenTickets { get; } = new();

        public List<OrderDTO> Receipts { get; } = new();

        /// <summary>주방 주문서 출력이 차례로 돌려줄 결과. 비어 있으면 성공.</summary>
        public Queue<bool> KitchenPrintResults { get; } = new();

        public Task<bool> PrintKitchenOrderAsync(OrderDTO order, IEnumerable<OrderDetailDTO> newItems)
        {
            KitchenTickets.Add((order, newItems.ToList()));
            return Task.FromResult(KitchenPrintResults.Count == 0 || KitchenPrintResults.Dequeue());
        }

        /// <summary>주방으로 간 취소 주문서(주문, 취소 항목, 사유).</summary>
        public List<(OrderDTO Order, List<OrderDetailDTO> Items, string Reason)> KitchenCancels { get; } = new();

        public Task<bool> PrintKitchenCancelAsync(OrderDTO order, IEnumerable<OrderDetailDTO> cancelledItems, string reason)
        {
            KitchenCancels.Add((order, cancelledItems.ToList(), reason));
            return Task.FromResult(KitchenPrintResults.Count == 0 || KitchenPrintResults.Dequeue());
        }

        /// <summary>주방으로 간 테이블 이동·합석 주문서.</summary>
        public List<(OrderDTO Order, List<OrderDetailDTO> Items, string From, string To, bool Merged)> TableChanges { get; } = new();

        public Task<bool> PrintKitchenTableChangeAsync(OrderDTO order, IEnumerable<OrderDetailDTO> movedItems, string fromTableName, string toTableName, bool merged)
        {
            TableChanges.Add((order, movedItems.ToList(), fromTableName, toTableName, merged));
            return Task.FromResult(KitchenPrintResults.Count == 0 || KitchenPrintResults.Dequeue());
        }

        public Task<bool> PrintReceiptAsync(OrderDTO order)
        {
            Receipts.Add(order);
            return Task.FromResult(true);
        }

        public Task<bool> ReprintReceiptAsync(OrderDTO order)
        {
            Receipts.Add(order);
            return Task.FromResult(true);
        }

        public Task<bool> PrintReceiptForPaymentHistoryAsync(PaymentHistoryDTO paymentHistory) => Task.FromResult(true);
    }

    /// <summary>켜 두면 모든 조회를 실패시켜, 화면이 불러오기 실패를 어떻게 다루는지 확인한다.</summary>
    public sealed class FailQueriesInterceptor : DbCommandInterceptor
    {
        public bool Enabled { get; set; }

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            ThrowIfEnabled();
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ThrowIfEnabled();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void ThrowIfEnabled()
        {
            if (Enabled)
            {
                throw new InvalidOperationException("조회 실패(테스트)");
            }
        }
    }

    /// <summary>조건에 맞는 저장을 실패시켜, 여러 단계로 된 처리가 부분 저장 없이 되돌아가는지 확인한다.</summary>
    public sealed class FailSaveInterceptor : SaveChangesInterceptor
    {
        /// <summary>저장 직전의 컨텍스트를 보고 true를 돌려주면 그 저장을 실패시킨다. null이면 아무것도 하지 않는다.</summary>
        public Func<DbContext, bool>? When { get; set; }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            ThrowIfMatched(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfMatched(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void ThrowIfMatched(DbContext? context)
        {
            if (context != null && When?.Invoke(context) == true)
            {
                throw new InvalidOperationException("저장 실패(테스트)");
            }
        }
    }

    /// <summary>켜 두면 결제 기록을 저장하는 순간 실패시켜, 결제 처리가 부분 저장 없이 끝나는지 확인한다.</summary>
    public sealed class FailPaymentSaveInterceptor : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            ThrowIfPaymentAdded(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ThrowIfPaymentAdded(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private void ThrowIfPaymentAdded(DbContext? context)
        {
            if (Enabled && context != null && context.ChangeTracker.Entries<PaymentTransaction>().Any(e => e.State == EntityState.Added))
            {
                throw new InvalidOperationException("결제 기록 저장 실패(테스트)");
            }
        }
    }
}
