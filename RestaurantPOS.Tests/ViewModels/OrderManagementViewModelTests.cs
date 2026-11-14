using Prism.Regions;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>주문 화면: 메뉴 담기, 주문 확정, 나가기 전 확인. 서비스는 실제 구현을 테스트 DB에 붙여 쓴다.</summary>
    public sealed class OrderManagementViewModelTests : IDisposable
    {
        private readonly SqliteTestDatabase _database = new();
        private readonly RecordingPrintService _printer = new();
        private readonly FakeDialogService _dialogs = new();
        private readonly FakeToastService _toasts = new();
        private readonly TestStore _store;

        public OrderManagementViewModelTests()
        {
            using var context = _database.CreateContext();
            _store = TestStore.Create(context);
        }

        public void Dispose() => _database.Dispose();

        private static NavigationContext NavigationTo(Table table) =>
            new(new FakeRegionNavigationService(), new Uri("OrderManagementView", UriKind.Relative), new NavigationParameters { { "tableId", table.TableId } });

        private async Task<OrderManagementViewModel> OpenTableAsync(Table table)
        {
            var viewModel = new OrderManagementViewModel(
                new UnitOfWork(_database.CreateContext()),
                new RegionManager(),
                new FakeMenuCacheService(_database),
                new OrderService(new UnitOfWork(_database.CreateContext()), _printer),
                _printer,
                null!,
                _dialogs,
                _toasts);
            viewModel.OnNavigatedTo(NavigationTo(table));
            await viewModel.LoadingTask!;
            return viewModel;
        }

        private static void Tap(OrderManagementViewModel viewModel, string menuName) =>
            viewModel.MenuItemClickCommand.Execute(viewModel.MenuItems.Single(m => m.ItemName == menuName));

        [Fact]
        public async Task 첫_주문과_추가_주문을_확정하면_새로_담은_메뉴만_주방으로_보내고_알린다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Assert.Equal("테이블1", viewModel.TableDisplayName);
            Assert.Equal(3, viewModel.MenuItems.Count);

            Tap(viewModel, "김치찌개");
            Tap(viewModel, "김치찌개");
            Tap(viewModel, "콜라");
            Assert.Equal(3, viewModel.PendingKitchenCount);
            Assert.True(await viewModel.ConfirmOrderAsync());

            Assert.Empty(viewModel.NewOrderItems);
            Assert.Equal(2, viewModel.ExistingOrderItems.Count);
            Assert.Equal(18000m, viewModel.TotalAmount);
            Assert.EndsWith("주방으로 보냈습니다. (메뉴 3개)", _toasts.Shown[^1].Message);

            Tap(viewModel, "불고기");
            Assert.True(await viewModel.ConfirmOrderAsync());

            Assert.Equal("추가 메뉴 1개를 주방으로 보냈습니다.", _toasts.Shown[^1].Message);
            Assert.Equal(30000m, viewModel.TotalAmount);
            Assert.Equal(2, _printer.KitchenTickets.Count);
            Assert.Equal("불고기", Assert.Single(_printer.KitchenTickets[1].Items).MenuItemName);

            using var context = _database.CreateContext();
            Assert.Equal(TableStatus.Occupied, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
        }

        [Fact]
        public async Task 다시_들어오면_주방에_보낸_메뉴를_불러온다()
        {
            var first = await OpenTableAsync(_store.Table2);
            Tap(first, "불고기");
            await first.ConfirmOrderAsync();

            var again = await OpenTableAsync(_store.Table2);

            Assert.Equal("불고기", Assert.Single(again.ExistingOrderItems).MenuItemName);
            Assert.Empty(again.NewOrderItems);
            Assert.Equal(12000m, again.TotalAmount);
        }

        [Fact]
        public async Task 품절_메뉴는_담지_않고_경고만_보여_준다()
        {
            using (var context = _database.CreateContext())
            {
                context.MenuItems.Single(m => m.ItemName == "콜라").IsAvailable = false;
                context.SaveChanges();
            }

            var viewModel = await OpenTableAsync(_store.Table2);
            Tap(viewModel, "콜라");

            Assert.Empty(viewModel.NewOrderItems);
            Assert.Equal(ToastKind.Warning, Assert.Single(_toasts.Shown).Kind);
        }

        [Fact]
        public async Task 보내지_않은_메뉴가_있으면_나가기_전에_묻고_계속_주문을_고르면_머문다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "불고기");
            _dialogs.ConfirmAnswers.Enqueue(false);

            bool? canLeave = null;
            viewModel.ConfirmNavigationRequest(NavigationTo(_store.Table1), result => canLeave = result);

            Assert.False(canLeave);
            Assert.Single(_dialogs.Confirms);
            Assert.Single(viewModel.NewOrderItems);
        }
    }
}
