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

        private readonly StubTableUIService _tableUi = new();

        private Task<TableManagementViewModel> OpenAsync(DateTime? now = null) => OpenAsync(now, new NavigationParameters());

        private async Task<TableManagementViewModel> OpenAsync(DateTime? now, NavigationParameters parameters)
        {
            var unitOfWork = new UnitOfWork(_database.CreateContext());
            var viewModel = new TableManagementViewModel(
                _tableUi,
                unitOfWork,
                new TableService(unitOfWork),
                new PaymentHistoryService(new UnitOfWork(_database.CreateContext())),
                _toasts,
                new BusinessClock(new FixedTimeProvider(now ?? Now), _preferences),
                _preferences);
            viewModel.OnNavigatedTo(new NavigationContext(new FakeRegionNavigationService(), new Uri("TableManagementView", UriKind.Relative), parameters));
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

        private static TableViewModel CardOf(TableManagementViewModel viewModel, string tableName) =>
            viewModel.Spaces.SelectMany(s => s.Tables).Single(t => t.DisplayName == tableName);

        [Fact]
        public async Task 경과_시간_색은_설정한_기준을_따르고_끄면_바뀌지_않는다()
        {
            // 데모 매장: 테이블1 7분, 테이블4 36분, 테이블8 74분
            var viewModel = await OpenAsync();
            Assert.Equal(ElapsedLevel.Normal, CardOf(viewModel, "테이블1").ElapsedLevel);
            Assert.Equal(ElapsedLevel.Warning, CardOf(viewModel, "테이블4").ElapsedLevel);
            Assert.Equal(ElapsedLevel.Critical, CardOf(viewModel, "테이블8").ElapsedLevel);
            Assert.Equal("1시간 14분", CardOf(viewModel, "테이블8").ElapsedText);

            _preferences.ElapsedWarningMinutes = 45;
            viewModel = await OpenAsync();
            Assert.Equal(ElapsedLevel.Normal, CardOf(viewModel, "테이블4").ElapsedLevel);     // 36분 < 45분
            Assert.Equal(ElapsedLevel.Warning, CardOf(viewModel, "테이블8").ElapsedLevel);    // 74분 < 90분

            _preferences.ElapsedWarningMinutes = 0;
            viewModel = await OpenAsync();
            Assert.Equal(ElapsedLevel.Normal, CardOf(viewModel, "테이블8").ElapsedLevel);
            Assert.Equal(ElapsedLevel.None, CardOf(viewModel, "테이블2").ElapsedLevel);       // 빈 테이블
        }

        [Fact]
        public async Task 추가_주문을_보내면_카드에_마지막으로_보낸_뒤_지난_시간이_따로_보인다()
        {
            var viewModel = await OpenAsync();
            Assert.Equal(string.Empty, CardOf(viewModel, "테이블8").LastOrderText);   // 첫 주문 뒤로 추가 주문이 없다

            int tableId;
            using (var context = _database.CreateContext())
            {
                tableId = context.Tables.Single(t => t.TableName == "테이블8").TableId;
            }

            var orders = new OrderService(new UnitOfWork(_database.CreateContext()), new RecordingPrintService());
            var order = (await orders.GetActiveOrderByTableIdAsync(tableId))!;
            int menuId;
            using (var context = _database.CreateContext())
            {
                menuId = context.MenuItems.First().MenuItemId;
            }

            await orders.AddOrderItemsAsync(order.OrderId, new[]
            {
                new RestaurantPOS.Core.DTOs.OrderItemDTO { MenuItemId = menuId, Quantity = 1, UnitPrice = 1000m, SubTotal = 1000m }
            });
            await orders.ConfirmPendingItemsAsync(order.OrderId);
            DateTime sentAt;
            using (var context = _database.CreateContext())
            {
                sentAt = context.OrderDetails.Where(d => d.OrderId == order.OrderId).Max(d => d.ConfirmedAt)!.Value;
            }

            // 추가 주문을 보낸 지 12분 뒤에 테이블 화면을 연다.
            viewModel = await OpenAsync(sentAt.AddMinutes(12));
            Assert.Equal(" · 추가 12분 전", CardOf(viewModel, "테이블8").LastOrderText);
            Assert.Equal(string.Empty, CardOf(viewModel, "테이블1").LastOrderText);
        }

        private string TableNameOf(int tableId)
        {
            using var context = _database.CreateContext();
            return context.Tables.Single(t => t.TableId == tableId).TableName;
        }

        [Fact]
        public async Task 포장_배달_대기는_진행_중인_주문만_보여_주고_빈_자리는_깔지_않는다()
        {
            var viewModel = await OpenAsync();

            Assert.Equal(new[] { "포장", "배달", "대기" }, viewModel.SystemSections.Select(s => s.Kind));
            var takeout = viewModel.SystemSections[0];
            Assert.Equal("포장-1", Assert.Single(takeout.Tables).DisplayName);
            Assert.Equal("진행 중 1건", takeout.CountText);
            Assert.Equal("새 포장 주문", takeout.NewOrderText);

            var waiting = viewModel.SystemSections[2];
            Assert.False(waiting.HasTables);
            Assert.Equal("진행 중인 대기 주문이 없습니다.", waiting.EmptyText);
            Assert.Equal(15, viewModel.SystemTables.Count);   // 집계에는 빈 자리까지 그대로 들어 있다
        }

        [Fact]
        public async Task 새_포장_주문은_빈_자리를_다시_쓰고_모두_쓰는_중이면_다음_번호를_만든다()
        {
            var viewModel = await OpenAsync();

            await viewModel.StartSystemOrderAsync("포장");
            Assert.Equal("포장-2", TableNameOf(_tableUi.MovedTo[^1]));   // 포장-1은 쓰는 중

            using (var context = _database.CreateContext())
            {
                foreach (var table in context.Tables.Where(t => t.TableName.StartsWith("포장-")))
                {
                    table.TableStatus = TableStatus.Occupied;
                }

                context.SaveChanges();
            }

            await viewModel.StartSystemOrderAsync("포장");
            Assert.Equal("포장-6", TableNameOf(_tableUi.MovedTo[^1]));

            // 주문을 받지 않고 나왔다면 그 자리를 다시 준다(번호가 계속 늘지 않는다).
            await viewModel.StartSystemOrderAsync("포장");
            Assert.Equal("포장-6", TableNameOf(_tableUi.MovedTo[^1]));
            using var check = _database.CreateContext();
            var created = check.Tables.Single(t => t.TableName == "포장-6");
            Assert.False(created.IsEditable);
            Assert.Equal(check.Spaces.Single(s => s.IsSystem).SpaceId, created.SpaceId);
            Assert.Equal(6, check.Tables.Count(t => t.TableName.StartsWith("포장-")));
            Assert.Empty(_toasts.Shown);
        }

        [Fact]
        public async Task 포장_주문_화면에서_돌아오면_포장_배달_대기_탭이_열려_있다()
        {
            int systemSpaceId;
            using (var context = _database.CreateContext())
            {
                systemSpaceId = context.Spaces.Single(s => s.IsSystem).SpaceId;
            }

            var viewModel = await OpenAsync(null, new NavigationParameters { { "spaceId", systemSpaceId } });

            Assert.True(viewModel.IsSystemTablesMode);
            Assert.Null(viewModel.SelectedSpace);
        }

        private sealed class StubTableUIService : ITableUIService
        {
            public List<int> MovedTo { get; } = new();

            public Task ShowTableOptionsAsync(TableViewModel table) => Task.CompletedTask;

            public Task ChangeTableStatusAsync(int tableId, TableStatus newStatus) => Task.CompletedTask;

            public Task MoveToOrderScreenAsync(int tableId)
            {
                MovedTo.Add(tableId);
                return Task.CompletedTask;
            }
        }
    }
}
