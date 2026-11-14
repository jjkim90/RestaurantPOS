using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RestaurantPOS.Data.Context
{
    /// <summary>
    /// 저장 직전에 생성·수정 시각을 채운다. SQL Server의 SYSDATETIME() 기본값을 대신해서
    /// SQLite와 SQL Server에서 같은 값이 들어가게 한다.
    /// </summary>
    public sealed class AuditTimestampInterceptor : SaveChangesInterceptor
    {
        public static AuditTimestampInterceptor Instance { get; } = new();

        private const string CreatedAt = nameof(CreatedAt);
        private const string UpdatedAt = nameof(UpdatedAt);

        private AuditTimestampInterceptor()
        {
        }

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            Stamp(eventData.Context);
            return base.SavingChanges(eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Stamp(eventData.Context);
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        private static void Stamp(DbContext? context)
        {
            if (context == null)
            {
                return;
            }

            var now = DateTime.Now;
            foreach (var entry in context.ChangeTracker.Entries())
            {
                if (entry.State == EntityState.Added && entry.Metadata.FindProperty(CreatedAt) != null)
                {
                    // 코드에서 이미 정한 시각(시드의 과거 주문 등)은 그대로 둔다.
                    var created = entry.Property(CreatedAt);
                    if (created.CurrentValue is DateTime value && value == default)
                    {
                        created.CurrentValue = now;
                    }
                }
                else if (entry.State == EntityState.Modified && entry.Metadata.FindProperty(UpdatedAt) != null)
                {
                    entry.Property(UpdatedAt).CurrentValue = now;
                }
            }
        }
    }
}
