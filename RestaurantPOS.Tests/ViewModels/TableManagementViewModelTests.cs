using Prism.Regions;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Data.Seeders;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Time;
using RestaurantPOS.WPF.Modules.TableModule.Services;
using RestaurantPOS.WPF.Modules.TableModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>테이블 맵의 상단 요약과 구역 칩. 데모 매장(홀 10·테라스 4·포장/배달/대기 15)으로 확인한다.</summary>
    public sealed class TableManagementViewModelTests : IDisposable
    {
        private static readonly DateTime Now = new(2026, 11, 13, 14, 0, 0);

        private readonly SqliteTestDatabase _database = new();
        private readonly FakeUserPreferences _preferences = new();
        private readonly FakeToastService _toasts = new();

        public TableManagementViewModelTests()
        {
            using var context = _database.CreateContext();
            new DatabaseSeeder(context).SeedAsync(Now).GetAwaiter().GetResult();
        }

        public void Dispose() => _database.Dispose();

        private async Task<TableManagementViewModel> OpenAsync(DateTime? now = null)
        {
            var unitOfWork = new UnitOfWork(_database.CreateContext());
            var viewModel = new TableManagementViewModel(
                new StubTableUIService(),
                unitOfWork,
                new TableService(unitOfWork),
                new PaymentHistoryService(new UnitOfWork(_database.CreateContext())),
                _toasts,
                new BusinessClock(new FixedTimeProvider(now ?? Now), _preferences));
            viewModel.OnNavigatedTo(new NavigationContext(new FakeRegionNavigationService(), new Uri("TableManagementView", UriKind.Relative)));
            await viewModel.LoadingTask!;
            return viewModel;
        }

        [Fact]
        public async Task 상단_요약은_어느_탭을_보든_매장_전체_기준이다()
        {
            var viewModel = await OpenAsync();
            var occupied = viewModel.OccupiedCount;
            var total = viewModel.TotalTableCount;
            var open = viewModel.OpenOrderAmount;
            var today = viewModel.TodaySales;

            Assert.Equal(6, occupied);        // 홀 5 + 테라스 1
            Assert.Equal(14, total);          // 홀 10 + 테라스 4 (포장·배달·대기 자리는 테이블이 아니다)
            Assert.True(open > 0);
            Assert.True(today > 0);

            viewModel.SelectedSpace = viewModel.Spaces.Single(s => s.SpaceName == "테라스");
            Assert.Equal((occupied, total, open, today), (viewModel.OccupiedCount, viewModel.TotalTableCount, viewModel.OpenOrderAmount, viewModel.TodaySales));

            viewModel.ShowSystemTablesCommand.Execute();
            Assert.True(viewModel.IsSystemTablesMode);
            Assert.Equal((occupied, total, open, today), (viewModel.OccupiedCount, viewModel.TotalTableCount, viewModel.OpenOrderAmount, viewModel.TodaySales));
        }

        [Fact]
        public async Task 구역_칩에는_그_구역의_사용_수를_붙이고_포장_배달_대기_칩에는_진행_건수를_붙인다()
        {
            var viewModel = await OpenAsync();

            Assert.Equal(new[] { "홀 5/10", "테라스 1/4" }, viewModel.Spaces.Select(s => s.ChipText));
            Assert.Equal(2, viewModel.SystemActiveCount);
            Assert.Equal("포장·배달·대기 2", viewModel.SystemChipText);
        }

        [Fact]
        public async Task 진행_중인_포장_배달_주문이_없으면_칩에_숫자를_붙이지_않는다()
        {
            using (var context = _database.CreateContext())
            {
                foreach (var table in context.Tables.Where(t => !t.IsEditable))
                {
                    table.TableStatus = TableStatus.Available;
                }

                context.SaveChanges();
            }

            var viewModel = await OpenAsync();

            Assert.Equal("포장·배달·대기", viewModel.SystemChipText);
        }

        private sealed class StubTableUIService : ITableUIService
        {
            public Task ShowTableOptionsAsync(TableViewModel table) => Task.CompletedTask;

            public Task ChangeTableStatusAsync(int tableId, TableStatus newStatus) => Task.CompletedTask;

            public Task MoveToOrderScreenAsync(int tableId) => Task.CompletedTask;
        }
    }
}
