using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;

namespace RestaurantPOS.Tests.Services
{
    /// <summary>메뉴 관리: 카테고리의 메뉴 개수. 앱처럼 DbContext 하나를 계속 쓰는 조건에서 확인한다.</summary>
    public sealed class MenuManagementServiceTests : IDisposable
    {
        private readonly SqliteTestDatabase _database = new();
        private readonly TestStore _store;

        public MenuManagementServiceTests()
        {
            using var context = _database.CreateContext();
            _store = TestStore.Create(context);
        }

        public void Dispose() => _database.Dispose();

        [Fact]
        public async Task 메뉴를_삭제하면_같은_화면에서_다시_읽은_카테고리_메뉴_개수가_줄어든다()
        {
            // 화면을 연 동안 같은 DbContext가 이미 읽은 메뉴를 추적하고 있어도, 삭제한 메뉴는 개수에서 빠져야 한다.
            var service = new MenuManagementService(new UnitOfWork(_database.CreateContext()), new FakeMenuCacheService(_database), Serilog.Core.Logger.None);
            var categoryId = _store.Kimchi.CategoryId;
            Assert.Equal(3, (await service.GetAllCategoriesAsync()).Single(c => c.CategoryId == categoryId).MenuItemCount);

            Assert.True(await service.DeleteMenuItemAsync(_store.Kimchi.MenuItemId));

            Assert.Equal(2, (await service.GetAllCategoriesAsync()).Single(c => c.CategoryId == categoryId).MenuItemCount);
            Assert.Equal(2, (await service.GetCategoryByIdAsync(categoryId))!.MenuItemCount);
        }
    }
}
