using RestaurantPOS.Core.Entities;
using RestaurantPOS.Tests.Infrastructure;

namespace RestaurantPOS.Tests.Data
{
    /// <summary>DB 기본값 대신 앱이 정하는 저장 규칙: 생성·수정 시각, 불리언 기본값, 금액 정수 저장.</summary>
    public sealed class StorageRulesTests : IDisposable
    {
        private readonly SqliteTestDatabase _database = new();

        public void Dispose() => _database.Dispose();

        [Fact]
        public void 새_행의_생성_시각은_비어_있을_때만_채운다()
        {
            var fixedTime = new DateTime(2026, 1, 2, 3, 4, 5);
            var before = DateTime.Now;
            using (var context = _database.CreateContext())
            {
                context.Spaces.AddRange(new Space { SpaceName = "자동" }, new Space { SpaceName = "지정", CreatedAt = fixedTime });
                context.SaveChanges();
            }

            using var check = _database.CreateContext();
            Assert.InRange(check.Spaces.Single(s => s.SpaceName == "자동").CreatedAt, before.AddSeconds(-1), DateTime.Now.AddSeconds(1));
            Assert.Equal(fixedTime, check.Spaces.Single(s => s.SpaceName == "지정").CreatedAt);
        }

        [Fact]
        public void 수정하면_수정_시각을_채운다()
        {
            int tableId;
            using (var context = _database.CreateContext())
            {
                tableId = TestStore.Create(context).Table1.TableId;
            }

            var before = DateTime.Now;
            using (var context = _database.CreateContext())
            {
                context.Tables.Single(t => t.TableId == tableId).TableName = "창가 1";
                context.SaveChanges();
            }

            using var check = _database.CreateContext();
            var updatedAt = check.Tables.Single(t => t.TableId == tableId).UpdatedAt;
            Assert.NotNull(updatedAt);
            Assert.InRange(updatedAt.Value, before.AddSeconds(-1), DateTime.Now.AddSeconds(1));
        }

        [Fact]
        public void 판매_중지와_비표시로_만든_값이_그대로_저장된다()
        {
            using (var context = _database.CreateContext())
            {
                var category = new Category { CategoryName = "숨김", IsActive = false };
                context.Categories.Add(category);
                context.SaveChanges();
                context.MenuItems.Add(new MenuItem { CategoryId = category.CategoryId, ItemName = "품절 메뉴", Price = 5000m, IsAvailable = false });
                context.SaveChanges();
            }

            using var check = _database.CreateContext();
            Assert.False(check.Categories.Single(c => c.CategoryName == "숨김").IsActive);
            Assert.False(check.MenuItems.Single(m => m.ItemName == "품절 메뉴").IsAvailable);
        }

        [Fact]
        public void SQLite에서도_금액으로_정렬하고_합계를_낸다()
        {
            using (var context = _database.CreateContext())
            {
                TestStore.Create(context);
            }

            using var check = _database.CreateContext();
            Assert.Equal(new[] { "콜라", "김치찌개", "불고기" }, check.MenuItems.OrderBy(m => m.Price).Select(m => m.ItemName).ToArray());
            Assert.Equal(22000m, check.MenuItems.Sum(m => m.Price));
            Assert.Equal(12000m, check.MenuItems.Where(m => m.Price > 10000m).Select(m => m.Price).Single());
        }
    }
}
