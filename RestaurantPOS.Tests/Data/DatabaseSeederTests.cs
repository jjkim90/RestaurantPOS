using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Seeders;
using RestaurantPOS.Tests.Infrastructure;

namespace RestaurantPOS.Tests.Data
{
    /// <summary>첫 실행 데모 데이터와 초기화.</summary>
    public sealed class DatabaseSeederTests : IDisposable
    {
        // 점심 영업 중인 시각으로 고정해 결과가 실행 시각에 따라 달라지지 않게 한다.
        private static readonly DateTime Now = new(2026, 11, 13, 14, 0, 0);

        private readonly SqliteTestDatabase _database = new();

        public void Dispose() => _database.Dispose();

        [Fact]
        public async Task 첫_실행_데이터는_영업_중인_매장_모양이고_한_번만_만든다()
        {
            using (var context = _database.CreateContext())
            {
                await new DatabaseSeeder(context).SeedAsync(Now);
            }

            using (var context = _database.CreateContext())
            {
                await new DatabaseSeeder(context).SeedAsync(Now.AddHours(1));
            }

            using var check = _database.CreateContext();
            Assert.Equal(3, check.Spaces.Count());
            Assert.Equal(29, check.Tables.Count());
            Assert.Equal(40, check.MenuItems.Count());
            Assert.Equal(2, check.MenuItems.Count(m => !m.IsAvailable));

            var open = check.Orders.Where(o => o.Status == "Pending").ToList();
            Assert.Equal(8, open.Count);
            Assert.Equal(8, check.Tables.Count(t => t.TableStatus == TableStatus.Occupied));
            Assert.Contains(open, o => Now - o.OrderDate > TimeSpan.FromMinutes(60));

            var todayPaid = check.Orders.Where(o => o.PaymentDate >= Now.Date).ToList();
            Assert.Equal(14, todayPaid.Count);
            Assert.Single(todayPaid, o => o.Status == "Cancelled");
            Assert.Single(check.PaymentTransactions.Where(p => p.SyncStatus == "Failed"));
            Assert.Single(check.PaymentTransactions.Where(p => p.ReferenceTransactionId != null));
            Assert.All(check.Orders.Where(o => o.PaymentDate != null), o => Assert.True(o.PaymentDate >= o.OrderDate));
            Assert.Equal(check.Orders.Count(), check.Orders.Select(o => o.OrderNumber).Distinct().Count());
        }

        [Fact]
        public async Task 자정_직후에_만들어도_오늘_결제가_영업일_저녁에_고르게_놓인다()
        {
            var justAfterMidnight = new DateTime(2026, 11, 15, 0, 50, 0);
            using (var context = _database.CreateContext())
            {
                await new DatabaseSeeder(context).SeedAsync(justAfterMidnight, businessDayCutoffHour: 5);
            }

            using var check = _database.CreateContext();
            var dayStart = new DateTime(2026, 11, 14, 5, 0, 0);
            var todayPaid = check.Orders.Where(o => o.PaymentDate >= dayStart).Select(o => o.PaymentDate!.Value).ToList();
            Assert.Equal(14, todayPaid.Count);
            Assert.All(todayPaid, paidAt => Assert.True(paidAt <= justAfterMidnight));
            Assert.True(todayPaid.Max() - todayPaid.Min() > TimeSpan.FromHours(3));
            Assert.Single(check.Orders.Where(o => o.PaymentDate >= dayStart && o.Status == "Cancelled"));
        }

        [Fact]
        public async Task 초기화하면_모든_데이터를_지우고_같은_모양으로_다시_만든다()
        {
            using (var context = _database.CreateContext())
            {
                await new DatabaseSeeder(context).SeedAsync(Now);
                context.Spaces.Add(new Core.Entities.Space { SpaceName = "2층" }); // 사용자가 추가한 데이터라고 가정
                await context.SaveChangesAsync();
            }

            using (var context = _database.CreateContext())
            {
                await new DatabaseSeeder(context).ResetAsync(Now);
            }

            using var check = _database.CreateContext();
            Assert.Equal(3, check.Spaces.Count());
            Assert.DoesNotContain(check.Spaces, s => s.SpaceName == "2층");
            Assert.Equal(4, check.Categories.Count());
            Assert.Equal(40, check.MenuItems.Count());
            Assert.Equal(8, check.Orders.Count(o => o.Status == "Pending"));
        }
    }
}
