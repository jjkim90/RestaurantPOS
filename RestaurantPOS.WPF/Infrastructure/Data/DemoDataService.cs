using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using RestaurantPOS.Data.Context;
using RestaurantPOS.Data.Seeders;
using RestaurantPOS.WPF.Infrastructure.Preferences;

namespace RestaurantPOS.WPF.Infrastructure.Data
{
    /// <summary>시스템 설정의 데모 데이터 초기화.</summary>
    public interface IDemoDataService
    {
        /// <summary>모든 주문·결제·메뉴·테이블 데이터를 지우고 데모 데이터로 다시 채운다.</summary>
        Task ResetAsync();
    }

    public sealed class DemoDataService : IDemoDataService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly RestaurantContext _sharedContext;
        private readonly IMemoryCache _cache;
        private readonly IUserPreferences _preferences;

        public DemoDataService(IServiceScopeFactory scopeFactory, RestaurantContext sharedContext, IMemoryCache cache, IUserPreferences preferences)
        {
            _scopeFactory = scopeFactory;
            _sharedContext = sharedContext;
            _cache = cache;
            _preferences = preferences;
        }

        public async Task ResetAsync()
        {
            using (var scope = _scopeFactory.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().ResetAsync(businessDayCutoffHour: _preferences.BusinessDayCutoffHour);
            }

            // 화면 서비스들이 함께 쓰는 DbContext가 지운 행을 붙잡고 있지 않게 하고, 메뉴 캐시도 비운다.
            _sharedContext.ChangeTracker.Clear();
            if (_cache is MemoryCache memoryCache)
            {
                memoryCache.Compact(1.0);
            }
        }
    }
}
