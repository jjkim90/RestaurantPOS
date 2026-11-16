using Prism.Regions;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>주문 화면: 메뉴 담기, 주문 확정, 나가기 전 확인. 서비스는 실제 구현을 테스트 DB에 붙여 쓴다.</summary>
    public sealed class OrderManagementViewModelTests : IDisposable
    {
        private readonly FailQueriesInterceptor _failQueries = new();
        private readonly SqliteTestDatabase _database;
        private readonly RecordingPrintService _printer = new();
        private readonly FakeDialogService _dialogs = new();
        private readonly FakeToastService _toasts = new();
        private readonly TestStore _store;

        public OrderManagementViewModelTests()
        {
            _database = new SqliteTestDatabase(_failQueries);
            using var context = _database.CreateContext();
            _store = TestStore.Create(context);
        }

        public void Dispose() => _database.Dispose();

        private static NavigationContext NavigationTo(Table table) =>
            new(new FakeRegionNavigationService(), new Uri("OrderManagementView", UriKind.Relative), new NavigationParameters { { "tableId", table.TableId } });

        private async Task<OrderManagementViewModel> OpenTableAsync(Table table)
        {
            var viewModel = CreateViewModel();
            await NavigateAsync(viewModel, table);
            return viewModel;
        }

        /// <summary>같은 화면 인스턴스로 다른 테이블에 들어간다(앱에서도 주문 화면은 하나를 다시 쓴다).</summary>
        private static async Task NavigateAsync(OrderManagementViewModel viewModel, Table table)
        {
            viewModel.OnNavigatedTo(NavigationTo(table));
            await viewModel.LoadingTask!;
        }

        private OrderManagementViewModel CreateViewModel()
        {
            // 앱에서는 화면과 서비스가 DbContext 하나를 함께 쓴다. 테스트도 같은 조건으로 맞춰야
            // 화면이 바꾼 테이블 상태를 서비스가 옛 값으로 보는 일이 없다.
            var unitOfWork = new UnitOfWork(_database.CreateContext());
            var viewModel = new OrderManagementViewModel(
                unitOfWork,
                new RegionManager(),
                new FakeMenuCacheService(_database),
                new OrderService(unitOfWork, _printer),
                _printer,
                null!,
                _dialogs,
                _toasts,
                new MenuManagementService(unitOfWork, new FakeMenuCacheService(_database), Serilog.Core.Logger.None),
                new TableService(unitOfWork));
            return viewModel;
        }

        private TablePickerItem PickerItem(Table table, TableStatus status = TableStatus.Available) =>
            new(table.TableId, table.SpaceId, table.TableName, status);

        [Fact]
        public async Task 테이블을_옮기면_보내지_않은_메뉴를_먼저_보내고_빈_테이블_중에서_골라_옮긴다()
        {
            var viewModel = await OpenWithSentKimchiAsync(1);
            Tap(viewModel, "콜라");
            _dialogs.ConfirmAnswers.Enqueue(true);                       // 보내고 이동
            _dialogs.ShowResults.Enqueue(PickerItem(_store.Table2));

            await viewModel.MoveTableAsync();

            Assert.Equal("주방으로 보내지 않은 메뉴가 있습니다", Assert.Single(_dialogs.Confirms));
            var picker = Assert.IsType<TablePickerDialogViewModel>(Assert.Single(_dialogs.Shown));
            Assert.Equal("테이블1 옮기기", picker.Title);
            var offered = Assert.Single(picker.Groups).Tables;
            Assert.Equal("테이블2", Assert.Single(offered).TableName);    // 지금 테이블은 목록에 없다
            Assert.True(offered[0].IsSelectable);

            Assert.Equal("테이블1 주문을 테이블2(으)로 옮겼습니다.", _toasts.Shown[^1].Message);
            Assert.False(viewModel.HasSavedOrder);
            using var context = _database.CreateContext();
            var order = context.Orders.Single();
            Assert.Equal(_store.Table2.TableId, order.TableId);
            Assert.Equal(10000m, order.TotalAmount);                     // 콜라까지 보낸 뒤 옮겼다
            Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Equal(TableStatus.Occupied, context.Tables.Single(t => t.TableId == _store.Table2.TableId).TableStatus);
            Assert.Single(_printer.TableChanges);
        }

        [Fact]
        public async Task 테이블_고르기를_닫으면_옮기지_않고_주문_화면에_남는다()
        {
            var viewModel = await OpenWithSentKimchiAsync(1);

            await viewModel.MoveTableAsync();

            Assert.Single(_dialogs.Shown);
            Assert.True(viewModel.HasSavedOrder);
            Assert.Single(viewModel.ExistingOrderItems);
            Assert.Empty(_printer.TableChanges);
        }

        [Fact]
        public async Task 사용_중인_테이블을_고르면_합석을_확인하고_두_주문을_합친다()
        {
            var other = await OpenTableAsync(_store.Table2);
            Tap(other, "콜라");
            await other.ConfirmOrderAsync();
            var viewModel = await OpenWithSentKimchiAsync(1);
            _dialogs.ShowResults.Enqueue(PickerItem(_store.Table2, TableStatus.Occupied));
            _dialogs.ConfirmAnswers.Enqueue(true);

            await viewModel.MoveTableAsync();

            var picker = Assert.IsType<TablePickerDialogViewModel>(_dialogs.Shown[^1]);
            var table2 = Assert.Single(Assert.Single(picker.Groups).Tables);
            Assert.True(table2.IsOccupied);
            Assert.True(table2.IsSelectable);
            Assert.Equal("사용중 · 합석", table2.StatusText);
            Assert.Equal("테이블2과(와) 합석할까요?", _dialogs.Confirms[^1]);
            Assert.Equal("테이블1 주문을 테이블2에 합쳤습니다.", _toasts.Shown[^1].Message);

            using var context = _database.CreateContext();
            var open = context.Orders.Single(o => o.Status == "Pending");
            Assert.Equal(_store.Table2.TableId, open.TableId);
            Assert.Equal(10000m, open.TotalAmount);
            Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.True(Assert.Single(_printer.TableChanges).Merged);
        }

        [Fact]
        public async Task 합석_확인에서_취소하면_아무것도_바뀌지_않는다()
        {
            var other = await OpenTableAsync(_store.Table2);
            Tap(other, "콜라");
            await other.ConfirmOrderAsync();
            var viewModel = await OpenWithSentKimchiAsync(1);
            _dialogs.ShowResults.Enqueue(PickerItem(_store.Table2, TableStatus.Occupied));
            _dialogs.ConfirmAnswers.Enqueue(false);

            await viewModel.MoveTableAsync();

            Assert.True(viewModel.HasSavedOrder);
            Assert.Empty(_printer.TableChanges);
            using var context = _database.CreateContext();
            Assert.Equal(2, context.Orders.Count(o => o.Status == "Pending"));
        }

        [Fact]
        public void 예약이나_정리_중인_테이블은_고를_수_없다()
        {
            var reserved = PickerItem(_store.Table2, TableStatus.Reserved);
            var picker = new TablePickerDialogViewModel("테이블1 옮기기", string.Empty, new[] { new TablePickerGroup("홀", new[] { reserved }) });

            Assert.False(reserved.IsSelectable);
            Assert.False(picker.HasSelectableTable);

            // 고를 수 없는 항목은 눌러도 창이 닫히지 않는다.
            var closed = false;
            picker.CloseRequested += (_, _) => closed = true;
            picker.SelectCommand.Execute(reserved);
            Assert.False(closed);
        }

        private async Task<OrderManagementViewModel> OpenWithSentKimchiAsync(int quantity)
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            for (var i = 0; i < quantity; i++)
            {
                Tap(viewModel, "김치찌개");
            }

            await viewModel.ConfirmOrderAsync();
            _toasts.Shown.Clear();
            return viewModel;
        }

        [Fact]
        public async Task 보낸_메뉴를_일부만_취소하면_금액에서_빼고_취소_기록과_새_메뉴는_남긴다()
        {
            var viewModel = await OpenWithSentKimchiAsync(2);
            Tap(viewModel, "콜라");   // 아직 보내지 않은 메뉴
            var row = Assert.Single(viewModel.ExistingOrderItems);
            Assert.NotEqual(0, row.OrderDetailId);
            _dialogs.ShowResults.Enqueue(new OrderCancelChoice(1, "고객 변심"));

            await viewModel.CancelSentItemAsync(row);

            var dialog = Assert.IsType<OrderCancelDialogViewModel>(Assert.Single(_dialogs.Shown));
            Assert.Equal(2, dialog.MaxQuantity);
            Assert.Equal(1, Assert.Single(viewModel.ExistingOrderItems).Quantity);
            var cancelled = Assert.Single(viewModel.CancelledOrderItems);
            Assert.Equal("김치찌개", cancelled.MenuItemName);
            Assert.Equal("고객 변심", cancelled.CancelReason);
            Assert.Equal(8000m, viewModel.ExistingOrderAmount);
            Assert.Equal(10000m, viewModel.TotalAmount);              // 남은 김치찌개 + 아직 안 보낸 콜라
            Assert.Equal("콜라", Assert.Single(viewModel.NewOrderItems).MenuItemName);
            Assert.Single(_printer.KitchenCancels);
            Assert.Equal("김치찌개 1개를 취소했습니다.", Assert.Single(_toasts.Shown).Message);
        }

        [Fact]
        public async Task 취소_창을_닫으면_아무것도_바뀌지_않는다()
        {
            var viewModel = await OpenWithSentKimchiAsync(2);

            await viewModel.CancelSentItemAsync(viewModel.ExistingOrderItems.Single());

            Assert.Equal(2, Assert.Single(viewModel.ExistingOrderItems).Quantity);
            Assert.Empty(viewModel.CancelledOrderItems);
            Assert.Empty(_printer.KitchenCancels);
            Assert.Empty(_toasts.Shown);
        }

        [Fact]
        public async Task 취소한_메뉴는_다시_들어와도_취소됨으로_보이고_다시_취소할_수_없다()
        {
            var viewModel = await OpenWithSentKimchiAsync(1);
            _dialogs.ShowResults.Enqueue(new OrderCancelChoice(1, "주문 실수"));
            await viewModel.CancelSentItemAsync(viewModel.ExistingOrderItems.Single());

            var again = await OpenTableAsync(_store.Table1);

            Assert.Empty(again.ExistingOrderItems);
            var cancelled = Assert.Single(again.CancelledOrderItems);
            Assert.Equal("주문 실수", cancelled.CancelReason);
            Assert.Equal(0m, again.TotalAmount);
            Assert.False(again.HasNoItems);

            _dialogs.Shown.Clear();
            await again.CancelSentItemAsync(cancelled);
            Assert.Empty(_dialogs.Shown);
        }

        [Fact]
        public async Task 주문을_취소하면_테이블이_비고_화면의_주문이_지워진다()
        {
            var viewModel = await OpenWithSentKimchiAsync(2);
            Tap(viewModel, "콜라");   // 보내지 않은 메뉴도 함께 버려진다
            Assert.True(viewModel.MoreActionsCommand.CanExecute());
            _dialogs.ShowResults.Enqueue(new OrderCancelChoice(1, "고객 변심"));

            await viewModel.CancelWholeOrderAsync();

            var dialog = Assert.IsType<OrderCancelDialogViewModel>(Assert.Single(_dialogs.Shown));
            Assert.Equal("테이블1 주문 취소", dialog.Title);
            Assert.Contains("아직 보내지 않은 메뉴 1개도 함께 버립니다.", dialog.Description);
            Assert.Equal("16,000원", dialog.AmountText);
            Assert.Equal("테이블1 주문을 취소했습니다.", Assert.Single(_toasts.Shown).Message);
            Assert.False(viewModel.HasSavedOrder);
            Assert.Empty(viewModel.ExistingOrderItems);
            Assert.Empty(viewModel.NewOrderItems);
            Assert.False(viewModel.MoreActionsCommand.CanExecute());

            using var context = _database.CreateContext();
            Assert.Equal("Cancelled", context.Orders.Single().Status);
            Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Equal("김치찌개", Assert.Single(Assert.Single(_printer.KitchenCancels).Items).MenuItemName);
        }

        [Fact]
        public async Task 주문이_없는_빈_테이블에서는_더보기를_쓸_수_없다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "콜라");

            Assert.False(viewModel.HasSavedOrder);
            Assert.False(viewModel.MoreActionsCommand.CanExecute());
            await viewModel.CancelWholeOrderAsync();
            Assert.Empty(_dialogs.Shown);
        }

        [Fact]
        public async Task 마지막_메뉴를_취소하면_테이블을_비울지_묻고_비우기를_고르면_주문을_닫는다()
        {
            var viewModel = await OpenWithSentKimchiAsync(1);
            _dialogs.ShowResults.Enqueue(new OrderCancelChoice(1, "주문 실수"));
            _dialogs.ConfirmAnswers.Enqueue(true);

            await viewModel.CancelSentItemAsync(viewModel.ExistingOrderItems.Single());

            Assert.Equal("남은 메뉴가 없습니다", Assert.Single(_dialogs.Confirms));
            Assert.False(viewModel.HasSavedOrder);
            using var context = _database.CreateContext();
            Assert.Equal("Cancelled", context.Orders.Single().Status);
            Assert.Equal(TableStatus.Available, context.Tables.Single(t => t.TableId == _store.Table1.TableId).TableStatus);
            Assert.Single(_printer.KitchenCancels);   // 메뉴 취소 때 한 번만 나간다(닫을 때는 보낼 메뉴가 없다)
        }

        [Fact]
        public async Task 취소_주문서가_안_나오면_다시_출력을_묻고_건너뛰면_경고한다()
        {
            var viewModel = await OpenWithSentKimchiAsync(2);
            _dialogs.ShowResults.Enqueue(new OrderCancelChoice(1, "품절"));
            _printer.KitchenPrintResults.Enqueue(false);
            _dialogs.ConfirmAnswers.Enqueue(false);

            await viewModel.CancelSentItemAsync(viewModel.ExistingOrderItems.Single());

            Assert.Equal("주방 주문서를 출력하지 못했습니다", Assert.Single(_dialogs.Confirms));
            Assert.Single(viewModel.CancelledOrderItems);   // 취소 자체는 저장됐다
            Assert.Equal(ToastKind.Warning, Assert.Single(_toasts.Shown).Kind);
        }

        [Fact]
        public async Task 주문_화면에서_품절로_바꾸면_저장되고_다시_판매로_돌릴_수_있다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            var cola = viewModel.MenuItems.Single(m => m.ItemName == "콜라");
            Assert.Equal("품절로 표시", cola.SoldOutMenuText);

            await viewModel.ToggleSoldOutAsync(cola);

            Assert.False(cola.IsAvailable);
            Assert.Equal("판매 재개", cola.SoldOutMenuText);
            Assert.Equal(ToastKind.Warning, _toasts.Shown[^1].Kind);
            using (var context = _database.CreateContext())
            {
                Assert.False(context.MenuItems.Single(m => m.ItemName == "콜라").IsAvailable);
            }

            // 품절 타일은 눌러도 담기지 않고 안내만 뜬다.
            Tap(viewModel, "콜라");
            Assert.Empty(viewModel.NewOrderItems);

            // 다른 테이블에서 열어도 품절로 보인다.
            var other = await OpenTableAsync(_store.Table2);
            Assert.False(other.MenuItems.Single(m => m.ItemName == "콜라").IsAvailable);

            await viewModel.ToggleSoldOutAsync(cola);
            Assert.True(cola.IsAvailable);
            Assert.Equal(ToastKind.Success, _toasts.Shown[^1].Kind);
            Tap(viewModel, "콜라");
            Assert.Single(viewModel.NewOrderItems);
        }

        [Fact]
        public async Task 담아_둔_메뉴를_품절로_바꿔도_담은_수량은_그대로_둔다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "콜라");
            Tap(viewModel, "콜라");

            await viewModel.ToggleSoldOutAsync(viewModel.MenuItems.Single(m => m.ItemName == "콜라"));

            Assert.Equal(2, Assert.Single(viewModel.NewOrderItems).Quantity);
            Assert.Contains("담아 둔 2개는 그대로 있습니다.", _toasts.Shown[^1].Message);
        }

        [Fact]
        public async Task 주방_주문서가_안_나오면_알리고_다시_출력하면_같은_메뉴로_보낸다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "김치찌개");
            Tap(viewModel, "콜라");
            _printer.KitchenPrintResults.Enqueue(false);   // 첫 출력 실패
            _printer.KitchenPrintResults.Enqueue(false);   // 다시 출력도 실패
            _dialogs.ConfirmAnswers.Enqueue(true);
            _dialogs.ConfirmAnswers.Enqueue(true);         // 세 번째 출력은 성공

            Assert.True(await viewModel.ConfirmOrderAsync());

            Assert.Equal(new[] { "주방 주문서를 출력하지 못했습니다", "주방 주문서를 출력하지 못했습니다" }, _dialogs.Confirms);
            Assert.Equal(3, _printer.KitchenTickets.Count);
            Assert.All(_printer.KitchenTickets, ticket =>
                Assert.Equal(new[] { "김치찌개", "콜라" }, ticket.Items.Select(i => i.MenuItemName).OrderBy(n => n)));
            Assert.Equal(ToastKind.Success, _toasts.Shown[^1].Kind);
            Assert.Equal(2, viewModel.ExistingOrderItems.Count);
        }

        [Fact]
        public async Task 주방_주문서_재출력을_건너뛰면_저장은_됐지만_주방에_안_갔다고_경고한다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "김치찌개");
            _printer.KitchenPrintResults.Enqueue(false);
            _dialogs.ConfirmAnswers.Enqueue(false);

            Assert.True(await viewModel.ConfirmOrderAsync());

            Assert.Single(_printer.KitchenTickets);
            var toast = _toasts.Shown[^1];
            Assert.Equal(ToastKind.Warning, toast.Kind);
            Assert.Contains("주방 주문서는 출력하지 못했습니다", toast.Message);
            Assert.Single(viewModel.ExistingOrderItems);   // 주문 자체는 저장됐다
        }

        [Fact]
        public async Task 불러오기에_실패하면_직전_테이블_주문을_남기지_않고_전송과_결제를_막는다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "김치찌개");
            await viewModel.ConfirmOrderAsync();
            Assert.Single(viewModel.ExistingOrderItems);
            viewModel.OnNavigatedFrom(NavigationTo(_store.Table1));

            _failQueries.Enabled = true;
            await NavigateAsync(viewModel, _store.Table2);

            Assert.True(viewModel.HasLoadError);
            Assert.False(viewModel.IsLoading);
            Assert.Empty(viewModel.ExistingOrderItems);
            Assert.Empty(viewModel.NewOrderItems);
            Assert.Equal(0m, viewModel.TotalAmount);
            Assert.False(viewModel.CanInteract);
            Assert.False(viewModel.ConfirmOrderCommand.CanExecute());
            Assert.False(viewModel.PaymentCommand.CanExecute());
            Assert.False(await viewModel.ConfirmOrderAsync());
        }

        [Fact]
        public async Task 다시_시도해_불러오면_새_테이블의_주문으로_이어진다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "김치찌개");
            await viewModel.ConfirmOrderAsync();
            viewModel.OnNavigatedFrom(NavigationTo(_store.Table1));
            _failQueries.Enabled = true;
            await NavigateAsync(viewModel, _store.Table2);

            _failQueries.Enabled = false;
            viewModel.RetryLoadCommand.Execute();
            await viewModel.LoadingTask!;

            Assert.False(viewModel.HasLoadError);
            Assert.Equal("테이블2", viewModel.TableDisplayName);
            Assert.Empty(viewModel.ExistingOrderItems);

            Tap(viewModel, "불고기");
            Assert.True(await viewModel.ConfirmOrderAsync());

            using var context = _database.CreateContext();
            var orders = context.Orders.ToList();
            Assert.Equal(2, orders.Count);
            var table1Order = orders.Single(o => o.TableId == _store.Table1.TableId);
            var table2Order = orders.Single(o => o.TableId == _store.Table2.TableId);
            Assert.Equal(8000m, table1Order.TotalAmount);   // 직전 테이블 주문에 붙지 않았다
            Assert.Equal(12000m, table2Order.TotalAmount);
        }

        [Fact]
        public async Task 다른_테이블로_들어가면_불러오기_전에_이전_주문부터_비운다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Tap(viewModel, "김치찌개");
            await viewModel.ConfirmOrderAsync();

            viewModel.OnNavigatedTo(NavigationTo(_store.Table2));

            // 불러오기가 끝나기를 기다리지 않아도 이미 비어 있어야 한다.
            Assert.Empty(viewModel.ExistingOrderItems);
            Assert.Equal(0m, viewModel.TotalAmount);
            await viewModel.LoadingTask!;
            Assert.Empty(viewModel.ExistingOrderItems);
        }

        private static void Tap(OrderManagementViewModel viewModel, string menuName) =>
            viewModel.MenuItemClickCommand.Execute(viewModel.MenuItems.Single(m => m.ItemName == menuName));

        [Fact]
        public async Task 첫_주문과_추가_주문을_확정하면_새로_담은_메뉴만_주방으로_보내고_알린다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Assert.Equal("테이블1", viewModel.TableDisplayName);
            Assert.Equal(3, viewModel.MenuItems.Count);

            Assert.Equal("주방 전송", viewModel.SendButtonText);
            Tap(viewModel, "김치찌개");
            Tap(viewModel, "김치찌개");
            Tap(viewModel, "콜라");
            Assert.Equal(3, viewModel.PendingKitchenCount);
            Assert.Equal("주방 전송 (3)", viewModel.SendButtonText);
            Assert.True(await viewModel.ConfirmOrderAsync());
            Assert.Equal("주방 전송", viewModel.SendButtonText);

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

        private static int Badge(OrderManagementViewModel viewModel, string menuName) =>
            viewModel.MenuItems.Single(m => m.ItemName == menuName).PendingQuantity;

        [Fact]
        public async Task 메뉴_타일의_배지는_담긴_수량을_따라간다()
        {
            var viewModel = await OpenTableAsync(_store.Table1);
            Assert.Equal(0, Badge(viewModel, "김치찌개"));

            Tap(viewModel, "김치찌개");
            Tap(viewModel, "김치찌개");
            Tap(viewModel, "콜라");
            Assert.Equal(2, Badge(viewModel, "김치찌개"));
            Assert.Equal(1, Badge(viewModel, "콜라"));
            Assert.Equal(0, Badge(viewModel, "불고기"));

            var kimchi = viewModel.NewOrderItems.Single(i => i.MenuItemName == "김치찌개");
            viewModel.IncreaseQuantityCommand.Execute(kimchi);
            Assert.Equal(3, Badge(viewModel, "김치찌개"));
            viewModel.DecreaseQuantityCommand.Execute(kimchi);
            viewModel.DecreaseQuantityCommand.Execute(kimchi);
            Assert.Equal(1, Badge(viewModel, "김치찌개"));

            viewModel.RemoveOrderItemCommand.Execute(viewModel.NewOrderItems.Single(i => i.MenuItemName == "콜라"));
            Assert.Equal(0, Badge(viewModel, "콜라"));

            // 카테고리를 다시 불러와도 담긴 수량이 타일에 다시 표시된다.
            viewModel.CategoryClickCommand.Execute(viewModel.Categories.Single());
            Assert.Equal(1, Badge(viewModel, "김치찌개"));

            await viewModel.ConfirmOrderAsync();
            Assert.All(viewModel.MenuItems, tile => Assert.False(tile.HasPending));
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
