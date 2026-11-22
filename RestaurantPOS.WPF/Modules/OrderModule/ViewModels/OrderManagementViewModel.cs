using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using Serilog;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace RestaurantPOS.WPF.Modules.OrderModule.ViewModels
{
    /// <summary>
    /// Order screen for one table. Items already sent to the kitchen are kept apart from new items,
    /// so confirming an additional order only sends (and prints) the new ones.
    /// </summary>
    public class OrderManagementViewModel : BindableBase, IConfirmNavigationRequest
    {
        private const string ActionCancelOrder = "cancel-order";
        private const string ActionMoveTable = "move-table";

        private readonly IUnitOfWork _unitOfWork;
        private readonly IRegionManager _regionManager;
        private readonly IMenuCacheService _menuCacheService;
        private readonly IOrderService _orderService;
        private readonly IPrintService _printService;
        private readonly IContainerProvider _containerProvider;
        private readonly IAppDialogService _dialogService;
        private readonly IToastService _toastService;
        private readonly IMenuManagementService _menuManagementService;
        private readonly ITableService _tableService;
        private readonly SemaphoreSlim _dbSemaphore = new(1, 1);

        private int _currentTableId;
        private int _currentOrderId;
        private int _currentSpaceId;
        private string _tableDisplayName = string.Empty;
        private CategoryViewModel? _selectedCategory;
        private decimal _totalAmount;
        private decimal _existingOrderAmount;
        private decimal _newOrderAmount;
        private bool _isBusy;
        private bool _isLoading;
        private string _loadError = string.Empty;

        public OrderManagementViewModel(
            IUnitOfWork unitOfWork,
            IRegionManager regionManager,
            IMenuCacheService menuCacheService,
            IOrderService orderService,
            IPrintService printService,
            IContainerProvider containerProvider,
            IAppDialogService dialogService,
            IToastService toastService,
            IMenuManagementService menuManagementService,
            ITableService tableService)
        {
            _menuManagementService = menuManagementService;
            _tableService = tableService;
            _unitOfWork = unitOfWork;
            _regionManager = regionManager;
            _menuCacheService = menuCacheService;
            _orderService = orderService;
            _printService = printService;
            _containerProvider = containerProvider;
            _dialogService = dialogService;
            _toastService = toastService;

            NewOrderItems.CollectionChanged += (_, _) => RaiseOrderStateChanged();
            ExistingOrderItems.CollectionChanged += (_, _) => RaiseOrderStateChanged();
            CancelledOrderItems.CollectionChanged += (_, _) => RaiseOrderStateChanged();

            BackToTableCommand = new DelegateCommand(OnBackToTable);
            CategoryClickCommand = new DelegateCommand<CategoryViewModel>(async category => await OnCategoryClickAsync(category));
            MenuItemClickCommand = new DelegateCommand<MenuItemViewModel>(OnMenuItemClick);
            RemoveOrderItemCommand = new DelegateCommand<OrderItemViewModel>(OnRemoveOrderItem);
            ConfirmOrderCommand = new DelegateCommand(async () => await ConfirmOrderAsync(), CanConfirmOrder);
            PaymentCommand = new DelegateCommand(async () => await PayAsync(), CanPayment);
            IncreaseQuantityCommand = new DelegateCommand<OrderItemViewModel>(OnIncreaseQuantity);
            DecreaseQuantityCommand = new DelegateCommand<OrderItemViewModel>(OnDecreaseQuantity);
            RetryLoadCommand = new DelegateCommand(() => LoadingTask = LoadTableInfoAsync(), () => !IsLoading);
            ToggleSoldOutCommand = new DelegateCommand<MenuItemViewModel>(async tile => await ToggleSoldOutAsync(tile));
            CancelSentItemCommand = new DelegateCommand<OrderItemViewModel>(async item => await CancelSentItemAsync(item));
            MoreActionsCommand = new DelegateCommand(async () => await ShowMoreActionsAsync(), () => HasSavedOrder && !IsBusy && CanInteract);
        }

        #region Properties
        public string TableDisplayName
        {
            get => _tableDisplayName;
            set => SetProperty(ref _tableDisplayName, value);
        }

        public ObservableCollection<CategoryViewModel> Categories { get; } = new();
        public ObservableCollection<MenuItemViewModel> MenuItems { get; } = new();

        /// <summary>Items already sent to the kitchen (read-only on this screen).</summary>
        public ObservableCollection<OrderItemViewModel> ExistingOrderItems { get; } = new();

        /// <summary>Items added now; only these are sent to the kitchen on confirm.</summary>
        public ObservableCollection<OrderItemViewModel> NewOrderItems { get; } = new();

        /// <summary>주방으로 보낸 뒤 취소한 메뉴. 금액에는 들어가지 않고 사유와 함께 기록으로 보여 준다.</summary>
        public ObservableCollection<OrderItemViewModel> CancelledOrderItems { get; } = new();

        public CategoryViewModel? SelectedCategory
        {
            get => _selectedCategory;
            set => SetProperty(ref _selectedCategory, value);
        }

        public decimal TotalAmount
        {
            get => _totalAmount;
            set => SetProperty(ref _totalAmount, value);
        }

        public decimal ExistingOrderAmount
        {
            get => _existingOrderAmount;
            set => SetProperty(ref _existingOrderAmount, value);
        }

        public decimal NewOrderAmount
        {
            get => _newOrderAmount;
            set => SetProperty(ref _newOrderAmount, value);
        }

        public bool HasExistingItems => ExistingOrderItems.Count > 0;
        public bool HasNewItems => NewOrderItems.Count > 0;
        public bool HasCancelledItems => CancelledOrderItems.Count > 0;

        /// <summary>이 테이블에 저장된(주방으로 한 번이라도 보낸) 주문이 있는지.</summary>
        public bool HasSavedOrder => _currentOrderId != 0;
        public bool HasNoItems => !HasExistingItems && !HasNewItems && !HasCancelledItems;

        /// <summary>Total quantity waiting to be sent to the kitchen.</summary>
        public int PendingKitchenCount => NewOrderItems.Sum(i => i.Quantity);

        /// <summary>전송 버튼 글자. 보낼 메뉴가 있으면 몇 개가 나가는지 버튼에 바로 보여 준다.</summary>
        public string SendButtonText => HasNewItems ? $"주방 전송 ({PendingKitchenCount})" : "주방 전송";

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    ConfirmOrderCommand.RaiseCanExecuteChanged();
                    PaymentCommand.RaiseCanExecuteChanged();
                    MoreActionsCommand.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>테이블·주문·메뉴를 불러오는 중.</summary>
        public bool IsLoading
        {
            get => _isLoading;
            private set
            {
                if (SetProperty(ref _isLoading, value))
                {
                    RaiseInteractionChanged();
                }
            }
        }

        /// <summary>불러오기에 실패했을 때 화면에 보여 줄 안내. 비어 있으면 정상.</summary>
        public string LoadError
        {
            get => _loadError;
            private set
            {
                if (SetProperty(ref _loadError, value))
                {
                    RaisePropertyChanged(nameof(HasLoadError));
                    RaiseInteractionChanged();
                }
            }
        }

        public bool HasLoadError => LoadError.Length > 0;

        /// <summary>
        /// 불러오는 중이거나 실패한 화면에서는 메뉴 담기·전송·결제를 막는다. 화면에 보이는 주문이 이 테이블의
        /// 실제 주문이라는 보장이 없는 상태에서 주문을 바꾸지 않기 위해서다.
        /// </summary>
        public bool CanInteract => !IsLoading && !HasLoadError;
        #endregion

        #region Commands
        public ICommand BackToTableCommand { get; }
        public ICommand CategoryClickCommand { get; }
        public ICommand MenuItemClickCommand { get; }
        public ICommand RemoveOrderItemCommand { get; }
        public DelegateCommand ConfirmOrderCommand { get; }
        public DelegateCommand PaymentCommand { get; }
        public ICommand IncreaseQuantityCommand { get; }
        public ICommand DecreaseQuantityCommand { get; }
        public DelegateCommand RetryLoadCommand { get; }

        /// <summary>메뉴 타일을 길게 눌러(마우스는 오른쪽 버튼) 품절과 판매 중을 바꾼다.</summary>
        public DelegateCommand<MenuItemViewModel> ToggleSoldOutCommand { get; }

        /// <summary>주방으로 보낸 메뉴 행을 눌러 취소한다.</summary>
        public DelegateCommand<OrderItemViewModel> CancelSentItemCommand { get; }

        /// <summary>주문 패널의 "더보기": 주문 취소처럼 자주 쓰지 않는 동작을 고른다.</summary>
        public DelegateCommand MoreActionsCommand { get; }
        #endregion

        #region Command Handlers
        private void OnBackToTable() => NavigateToTables();

        private void NavigateToTables()
        {
            var parameters = new NavigationParameters
            {
                { "spaceId", _currentSpaceId }
            };
            _regionManager.RequestNavigate("MainRegion", "TableManagementView", parameters);
        }

        private async Task OnCategoryClickAsync(CategoryViewModel? category)
        {
            if (category == null)
            {
                return;
            }

            try
            {
                await SelectCategoryAsync(category);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "메뉴 로드 실패 - CategoryId: {CategoryId}", category.CategoryId);
                _toastService.Show($"{category.CategoryName} 메뉴를 불러오지 못했습니다. 다시 눌러 보세요.", ToastKind.Error);
            }
        }

        private async Task SelectCategoryAsync(CategoryViewModel category)
        {
            if (SelectedCategory != null)
            {
                SelectedCategory.IsSelected = false;
            }

            SelectedCategory = category;
            category.IsSelected = true;
            await LoadMenuItemsAsync(category.CategoryId);
        }

        private void OnMenuItemClick(MenuItemViewModel? menuItem)
        {
            if (menuItem == null || !CanInteract)
            {
                return;
            }

            if (!menuItem.IsAvailable)
            {
                _toastService.Show($"{menuItem.ItemName}은(는) 품절입니다.", ToastKind.Warning);
                return;
            }

            var existingItem = NewOrderItems.FirstOrDefault(x => x.MenuItemId == menuItem.MenuItemId);
            if (existingItem != null)
            {
                if (existingItem.Quantity < OrderItemViewModel.MaxQuantity)
                {
                    existingItem.Quantity++;
                }
            }
            else
            {
                var newItem = new OrderItemViewModel
                {
                    MenuItemId = menuItem.MenuItemId,
                    MenuItemName = menuItem.ItemName,
                    UnitPrice = menuItem.Price,
                    Quantity = 1,
                    IsNewItem = true
                };
                newItem.PropertyChanged += OnNewItemChanged;
                NewOrderItems.Add(newItem);
            }

            UpdateTotalAmount();
        }

        /// <summary>
        /// 영업 중에 재료가 떨어지면 설정 화면까지 가지 않고 주문 화면에서 바로 품절로 바꾼다.
        /// 이미 담아 둔 수량은 건드리지 않는다(보낼지 뺄지는 직원이 정한다).
        /// </summary>
        internal async Task ToggleSoldOutAsync(MenuItemViewModel? tile)
        {
            if (tile == null || !CanInteract)
            {
                return;
            }

            try
            {
                bool nowAvailable;
                await _dbSemaphore.WaitAsync();
                try
                {
                    var menuItem = await _menuManagementService.GetMenuItemByIdAsync(tile.MenuItemId)
                        ?? throw new InvalidOperationException("메뉴를 찾을 수 없습니다. 메뉴 관리에서 삭제됐을 수 있습니다.");
                    menuItem.IsAvailable = !tile.IsAvailable;
                    nowAvailable = (await _menuManagementService.UpdateMenuItemAsync(menuItem)).IsAvailable; // 메뉴 캐시도 함께 비워진다
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                tile.IsAvailable = nowAvailable;
                if (nowAvailable)
                {
                    _toastService.Show($"'{tile.ItemName}' 판매를 다시 시작했습니다.", ToastKind.Success);
                }
                else
                {
                    var pending = tile.PendingQuantity > 0 ? $" 담아 둔 {tile.PendingQuantity}개는 그대로 있습니다." : string.Empty;
                    _toastService.Show($"'{tile.ItemName}'을(를) 품절로 표시했습니다.{pending}", ToastKind.Warning);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "품절 전환 실패 - MenuItemId: {MenuItemId}", tile.MenuItemId);
                _toastService.Show($"'{tile.ItemName}'의 판매 상태를 바꾸지 못했습니다.", ToastKind.Error);
            }
        }

        private void OnNewItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OrderItemViewModel.SubTotal))
            {
                UpdateTotalAmount();
                RaisePropertyChanged(nameof(PendingKitchenCount));
                RaisePropertyChanged(nameof(SendButtonText));
            }
        }

        private void OnRemoveOrderItem(OrderItemViewModel? orderItem)
        {
            if (orderItem == null || !orderItem.IsNewItem || !NewOrderItems.Contains(orderItem))
            {
                return;
            }

            orderItem.PropertyChanged -= OnNewItemChanged;
            NewOrderItems.Remove(orderItem);
            UpdateTotalAmount();
        }

        private void OnIncreaseQuantity(OrderItemViewModel? orderItem)
        {
            if (orderItem is { IsNewItem: true } && orderItem.Quantity < OrderItemViewModel.MaxQuantity)
            {
                orderItem.Quantity++;
            }
        }

        // Decreasing below one removes the line, matching what staff expect from a touch stepper.
        private void OnDecreaseQuantity(OrderItemViewModel? orderItem)
        {
            if (orderItem is not { IsNewItem: true })
            {
                return;
            }

            if (orderItem.Quantity > 1)
            {
                orderItem.Quantity--;
            }
            else
            {
                OnRemoveOrderItem(orderItem);
            }
        }

        /// <summary>
        /// Sends the new items to the kitchen. Returns true when the order was saved.
        /// </summary>
        internal async Task<bool> ConfirmOrderAsync()
        {
            if (!NewOrderItems.Any() || IsBusy || !CanInteract)
            {
                return false;
            }

            IsBusy = true;
            try
            {
                var newOrderItems = NewOrderItems.Select(oi => new OrderItemDTO
                {
                    MenuItemId = oi.MenuItemId,
                    MenuItemName = oi.MenuItemName,
                    Quantity = oi.Quantity,
                    UnitPrice = oi.UnitPrice,
                    SubTotal = oi.SubTotal
                }).ToList();
                var sentCount = newOrderItems.Sum(i => i.Quantity);
                var isFirstOrder = _currentOrderId == 0;

                OrderDTO updatedOrder;
                if (!isFirstOrder)
                {
                    updatedOrder = await _orderService.AddOrderItemsAsync(_currentOrderId, newOrderItems);
                }
                else
                {
                    var order = await _orderService.GetOrCreateActiveOrderAsync(_currentTableId);
                    _currentOrderId = order.OrderId;
                    updatedOrder = await _orderService.AddOrderItemsAsync(_currentOrderId, newOrderItems);

                    // 첫 주문일 때만 테이블을 사용중으로 바꿈
                    await _dbSemaphore.WaitAsync();
                    try
                    {
                        var table = await _unitOfWork.TableRepository.GetByIdAsync(_currentTableId);
                        if (table != null && table.TableStatus == Core.Enums.TableStatus.Available)
                        {
                            table.TableStatus = Core.Enums.TableStatus.Occupied;
                            table.UpdatedAt = DateTime.Now;
                            table.LastOrderTime = DateTime.Now;
                            _unitOfWork.TableRepository.Update(table);
                            await _unitOfWork.SaveChangesAsync();
                        }
                    }
                    finally
                    {
                        _dbSemaphore.Release();
                    }
                }

                // 새 항목만 주방으로 전송. 주방 출력은 OrderService에서 처리.
                var sendResult = await _orderService.ConfirmPendingItemsAsync(_currentOrderId);

                // 보낸 메뉴는 저장된 주문으로 다시 그린다. 행마다 주문 항목 ID가 있어야 나중에 취소할 수 있다.
                foreach (var item in NewOrderItems)
                {
                    item.PropertyChanged -= OnNewItemChanged;
                }

                NewOrderItems.Clear();
                ApplyOrder(sendResult.Order);

                // 주문은 저장됐다. 주방 주문서가 안 나왔으면 주방은 모르는 상태이므로 반드시 알리고 다시 출력을 권한다.
                if (sendResult.Printed || await RetryKitchenPrintAsync(
                        $"메뉴 {sentCount}개는 주문에 저장됐지만 주방에는 전달되지 않았습니다.",
                        () => _printService.PrintKitchenOrderAsync(sendResult.Order, sendResult.SentItems),
                        sendResult.Order.OrderId))
                {
                    var message = isFirstOrder
                        ? $"주문 {updatedOrder.OrderNumber}을(를) 주방으로 보냈습니다. (메뉴 {sentCount}개)"
                        : $"추가 메뉴 {sentCount}개를 주방으로 보냈습니다.";
                    _toastService.Show(message, ToastKind.Success);
                }
                else
                {
                    _toastService.Show(
                        $"메뉴 {sentCount}개는 주문에 저장했지만 주방 주문서는 출력하지 못했습니다. 주방에 직접 알려 주세요.",
                        ToastKind.Warning, TimeSpan.FromSeconds(6));
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "주방 전송 실패 - TableId: {TableId}, OrderId: {OrderId}", _currentTableId, _currentOrderId);
                await _dialogService.AlertAsync("주방으로 보내지 못했습니다", ex.Message, DialogTone.Danger);
                return false;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// 주방 주문서(전송·취소) 출력에 실패했을 때 같은 내용으로 다시 출력할지 묻는다. 건너뛰기를 고를 때까지,
        /// 다시 출력이 실패하면 계속 묻는다. 출력에 성공하면 true.
        /// </summary>
        private async Task<bool> RetryKitchenPrintAsync(string whatWasSaved, Func<Task<bool>> reprint, int orderId)
        {
            while (true)
            {
                var retry = await _dialogService.ConfirmAsync(
                    "주방 주문서를 출력하지 못했습니다",
                    $"{whatWasSaved} 프린터를 확인한 뒤 다시 출력할까요?",
                    "다시 출력",
                    "건너뛰기");
                if (!retry)
                {
                    return false;
                }

                try
                {
                    if (await reprint())
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "주방 주문서 재출력 실패 - OrderId: {OrderId}", orderId);
                }
            }
        }

        /// <summary>
        /// 주방으로 보낸 메뉴를 취소한다. 수량과 사유를 고르면 주문 금액에서 빼고 주방에 취소 주문서를 보낸다.
        /// 아직 보내지 않은 새 메뉴는 그대로 둔다.
        /// </summary>
        internal async Task CancelSentItemAsync(OrderItemViewModel? item)
        {
            if (item == null || item.IsNewItem || item.IsCancelled || item.OrderDetailId == 0 || IsBusy || !CanInteract)
            {
                return;
            }

            var dialog = OrderCancelDialogViewModel.ForItem(item.MenuItemName, item.Quantity, item.UnitPrice);
            if (await _dialogService.ShowAsync(dialog) is not OrderCancelChoice choice)
            {
                return;
            }

            string? closeOrderReason = null;
            IsBusy = true;
            try
            {
                KitchenSendResult result;
                await _dbSemaphore.WaitAsync();
                try
                {
                    result = await _orderService.CancelOrderItemAsync(item.OrderDetailId, choice.Quantity, choice.Reason);
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                ApplyOrder(result.Order);

                var printed = result.Printed || await RetryKitchenPrintAsync(
                    "취소는 저장됐지만 주방에는 전달되지 않았습니다.",
                    () => _printService.PrintKitchenCancelAsync(result.Order, result.SentItems, choice.Reason),
                    result.Order.OrderId);
                if (printed)
                {
                    _toastService.Show($"{item.MenuItemName} {choice.Quantity}개를 취소했습니다.", ToastKind.Success);
                }
                else
                {
                    _toastService.Show(
                        $"{item.MenuItemName} {choice.Quantity}개를 취소했지만 취소 주문서는 출력하지 못했습니다. 주방에 직접 알려 주세요.",
                        ToastKind.Warning, TimeSpan.FromSeconds(6));
                }

                // 남은 메뉴가 하나도 없으면 테이블이 "사용 중"으로 남지 않게 주문을 닫을지 묻는다.
                if (!ExistingOrderItems.Any() && !NewOrderItems.Any() && await _dialogService.ConfirmAsync(
                        "남은 메뉴가 없습니다",
                        $"{TableDisplayName}의 주문을 닫고 테이블을 비울까요? 그대로 두면 테이블은 사용 중으로 남습니다.",
                        "테이블 비우기",
                        "그대로 두기"))
                {
                    closeOrderReason = choice.Reason;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "주문 메뉴 취소 실패 - OrderDetailId: {OrderDetailId}", item.OrderDetailId);
                await _dialogService.AlertAsync("메뉴를 취소하지 못했습니다", ex.Message, DialogTone.Danger);
            }
            finally
            {
                IsBusy = false;
            }

            if (closeOrderReason != null)
            {
                await CloseOrderAsync(closeOrderReason, $"{TableDisplayName}을(를) 비웠습니다.");
            }
        }

        private async Task ShowMoreActionsAsync()
        {
            if (!HasSavedOrder || IsBusy || !CanInteract)
            {
                return;
            }

            var sheet = new ActionSheetViewModel($"{TableDisplayName} 주문", new[]
            {
                new ActionSheetItem(ActionMoveTable, "테이블 이동", "손님이 자리를 옮겼을 때 주문을 다른 테이블로 옮깁니다.",
                    Wpf.Ui.Controls.SymbolRegular.ArrowSwap24),
                new ActionSheetItem(ActionCancelOrder, "주문 취소", "주문한 메뉴를 모두 취소하고 테이블을 비웁니다.",
                    Wpf.Ui.Controls.SymbolRegular.DismissCircle24, isDestructive: true)
            });

            switch (await _dialogService.ShowAsync(sheet) as string)
            {
                case ActionMoveTable:
                    await MoveTableAsync();
                    break;
                case ActionCancelOrder:
                    await CancelWholeOrderAsync();
                    break;
            }
        }

        /// <summary>
        /// 주문을 다른 테이블로 옮긴다. 보내지 않은 메뉴가 있으면 먼저 주방으로 보낼지 묻고(옮긴 뒤에는 화면을
        /// 나가므로 그대로 두면 사라진다), 홀별 테이블 중에서 고른다. 빈 테이블이면 이동, 사용 중이면 합석이다.
        /// </summary>
        internal async Task MoveTableAsync()
        {
            if (!HasSavedOrder || IsBusy || !CanInteract)
            {
                return;
            }

            try
            {
                if (NewOrderItems.Any())
                {
                    var sendFirst = await _dialogService.ConfirmAsync(
                        "주방으로 보내지 않은 메뉴가 있습니다",
                        $"담은 메뉴 {PendingKitchenCount}개를 먼저 주방으로 보내고 테이블을 옮길까요?",
                        "보내고 이동",
                        "취소");
                    if (!sendFirst || !await ConfirmOrderAsync())
                    {
                        return;
                    }
                }

                var picker = await CreateTablePickerAsync();
                if (await _dialogService.ShowAsync(picker) is not TablePickerItem target)
                {
                    return;
                }

                // 사용 중인 테이블을 골랐으면 두 주문이 하나로 합쳐진다는 것을 한 번 더 확인한다.
                if (target.IsOccupied && !await _dialogService.ConfirmAsync(
                        $"{target.TableName}과(와) 합석할까요?",
                        $"{TableDisplayName}의 메뉴를 {target.TableName} 주문에 합칩니다. 합친 뒤에는 한 주문으로 계산하고, {TableDisplayName}은(는) 비워집니다.",
                        "합석",
                        "취소"))
                {
                    return;
                }

                IsBusy = true;
                TableChangeResult result;
                await _dbSemaphore.WaitAsync();
                try
                {
                    result = await _orderService.MoveOrderAsync(_currentOrderId, target.TableId, allowMerge: target.IsOccupied);
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                var printed = result.Printed || await RetryKitchenPrintAsync(
                    $"{(result.Merged ? "합석" : "테이블 이동")}은 저장됐지만 주방에는 전달되지 않았습니다.",
                    () => _printService.PrintKitchenTableChangeAsync(result.Order, result.MovedItems, result.FromTableName, result.ToTableName, result.Merged),
                    result.Order.OrderId);
                var done = result.Merged
                    ? $"{result.FromTableName} 주문을 {result.ToTableName}에 합쳤습니다."
                    : $"{result.FromTableName} 주문을 {result.ToTableName}(으)로 옮겼습니다.";
                if (printed)
                {
                    _toastService.Show(done, ToastKind.Success);
                }
                else
                {
                    _toastService.Show($"{done} 주방 주문서는 출력하지 못했으니 주방에 직접 알려 주세요.", ToastKind.Warning, TimeSpan.FromSeconds(6));
                }

                // 옮긴 테이블이 있는 홀을 보여 준다.
                _currentSpaceId = target.SpaceId;
                ResetOrderState();
                NavigateToTables();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "테이블 이동 실패 - OrderId: {OrderId}", _currentOrderId);
                await _dialogService.AlertAsync("테이블을 옮기지 못했습니다", ex.Message, DialogTone.Danger);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>지금 테이블을 뺀 매장 테이블을 홀별로 모아 고르기 창을 만든다(포장·배달·대기 자리는 제외).</summary>
        private async Task<TablePickerDialogViewModel> CreateTablePickerAsync()
        {
            var groups = new List<TablePickerGroup>();
            await _dbSemaphore.WaitAsync();
            try
            {
                var spaces = await _unitOfWork.SpaceRepository.Query()
                    .AsNoTracking()
                    .Where(s => s.IsActive && !s.IsSystem)
                    .OrderBy(s => s.SpaceId)
                    .ToListAsync();
                foreach (var space in spaces)
                {
                    var tables = await _tableService.GetTablesBySpaceAsync(space.SpaceId);
                    groups.Add(new TablePickerGroup(space.SpaceName, tables
                        .Where(t => t.TableId != _currentTableId)
                        .OrderBy(t => t.TableNumber)
                        .Select(t => new TablePickerItem(t.TableId, t.SpaceId, t.TableName, t.TableStatus))
                        .ToList()));
                }
            }
            finally
            {
                _dbSemaphore.Release();
            }

            return new TablePickerDialogViewModel(
                $"{TableDisplayName} 옮기기",
                "빈 테이블을 고르면 옮기고, 사용 중인 테이블을 고르면 그 주문에 합칩니다(합석).",
                groups);
        }

        /// <summary>결제 전 주문을 통째로 취소한다. 사유를 고르면 주문을 닫고 테이블을 비운 뒤 테이블 화면으로 돌아간다.</summary>
        internal async Task CancelWholeOrderAsync()
        {
            if (!HasSavedOrder || IsBusy || !CanInteract)
            {
                return;
            }

            var unsent = HasNewItems ? $" 아직 보내지 않은 메뉴 {PendingKitchenCount}개도 함께 버립니다." : string.Empty;
            var dialog = OrderCancelDialogViewModel.ForOrder(
                TableDisplayName,
                ExistingOrderAmount,
                "주문한 메뉴를 모두 취소하고 테이블을 비웁니다. 주방에는 취소 주문서를 보냅니다." + unsent);
            if (await _dialogService.ShowAsync(dialog) is not OrderCancelChoice choice)
            {
                return;
            }

            await CloseOrderAsync(choice.Reason, $"{TableDisplayName} 주문을 취소했습니다.");
        }

        private async Task CloseOrderAsync(string reason, string doneMessage)
        {
            IsBusy = true;
            try
            {
                KitchenSendResult result;
                await _dbSemaphore.WaitAsync();
                try
                {
                    result = await _orderService.CancelOrderAsync(_currentOrderId, reason);
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                var printed = result.Printed || await RetryKitchenPrintAsync(
                    "주문 취소는 저장됐지만 주방에는 전달되지 않았습니다.",
                    () => _printService.PrintKitchenCancelAsync(result.Order, result.SentItems, reason),
                    result.Order.OrderId);
                if (printed)
                {
                    _toastService.Show(doneMessage, ToastKind.Success);
                }
                else
                {
                    _toastService.Show($"{doneMessage} 취소 주문서는 출력하지 못했으니 주방에 직접 알려 주세요.", ToastKind.Warning, TimeSpan.FromSeconds(6));
                }

                // 보내지 않은 메뉴까지 비워야 화면을 나갈 때 "버리고 나가기"를 다시 묻지 않는다.
                ResetOrderState();
                NavigateToTables();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "주문 취소 실패 - OrderId: {OrderId}", _currentOrderId);
                await _dialogService.AlertAsync("주문을 취소하지 못했습니다", ex.Message, DialogTone.Danger);
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// Sends unsent items first (after asking), then opens the in-app payment overlay. On success the
        /// order, table and payment history are updated together by OrderService.ProcessPaymentAsync.
        /// </summary>
        private async Task PayAsync()
        {
            if (IsBusy || !CanInteract)
            {
                return;
            }

            try
            {
                if (NewOrderItems.Any())
                {
                    var sendFirst = await _dialogService.ConfirmAsync(
                        "주방으로 보내지 않은 메뉴가 있습니다",
                        $"담은 메뉴 {PendingKitchenCount}개를 먼저 주방으로 보내고 결제할까요?",
                        "보내고 결제",
                        "취소");
                    if (!sendFirst || !await ConfirmOrderAsync())
                    {
                        return;
                    }
                }

                if (_currentOrderId == 0 || !ExistingOrderItems.Any())
                {
                    await _dialogService.AlertAsync("결제할 주문이 없습니다", "메뉴를 담아 주방으로 보낸 뒤 결제하세요.", DialogTone.Warning);
                    return;
                }

                if (await _orderService.RecoverCardApprovalAsync(_currentOrderId))
                {
                    ResetOrderState();
                    _toastService.Show("기존 카드 승인을 확인해 결제 내역에 반영했습니다.");
                    NavigateToTables();
                    return;
                }

                OrderDTO? currentOrder;
                await _dbSemaphore.WaitAsync();
                try
                {
                    currentOrder = await _orderService.GetOrderWithDetailsAsync(_currentOrderId);
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                if (currentOrder == null)
                {
                    await _dialogService.AlertAsync("주문 정보를 찾을 수 없습니다", "테이블 화면에서 다시 열어 주세요.", DialogTone.Danger);
                    return;
                }

                var paymentViewModel = _containerProvider.Resolve<PaymentViewModel>();
                paymentViewModel.Order = currentOrder;
                var outcome = await _dialogService.ShowAsync(paymentViewModel) as PaymentOutcome;
                if (outcome is null)
                {
                    return;
                }

                IsBusy = true;
                Log.Information("결제 완료 - OrderId: {OrderId}, Method: {Method}",
                    _currentOrderId, outcome.Method);

                OrderDTO completedOrder;
                await _dbSemaphore.WaitAsync();
                try
                {
                    completedOrder = await _orderService.ProcessPaymentAsync(_currentOrderId, outcome.Method, outcome.PaymentKey, outcome.TransactionId);
                }
                finally
                {
                    _dbSemaphore.Release();
                }

                ResetOrderState();

                var paidText = outcome.Method == "Cash"
                    ? $"현금 {outcome.Amount:N0}원 결제를 마쳤습니다." + (outcome.Change > 0 ? $" 거스름돈 {outcome.Change:N0}원" : string.Empty)
                    : $"카드 {outcome.Amount:N0}원 결제를 마쳤습니다.";
                _toastService.Show(paidText, ToastKind.Success, TimeSpan.FromSeconds(4));

                if (!await _printService.PrintReceiptAsync(completedOrder))
                {
                    var retry = await _dialogService.ConfirmAsync(
                        "영수증을 출력하지 못했습니다",
                        "프린터 연결을 확인한 뒤 다시 출력할까요? 결제는 이미 완료되었습니다.",
                        "다시 출력",
                        "건너뛰기");
                    if (retry)
                    {
                        await _printService.PrintReceiptAsync(completedOrder);
                    }
                }

                NavigateToTables();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제 처리 중 오류 - CurrentOrderId: {OrderId}", _currentOrderId);
                await _dialogService.AlertAsync("결제를 처리하지 못했습니다", ex.Message, DialogTone.Danger);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private bool CanConfirmOrder() => NewOrderItems.Any() && !IsBusy && CanInteract;
        private bool CanPayment() => (ExistingOrderItems.Any() || NewOrderItems.Any()) && !IsBusy && CanInteract;
        #endregion

        #region Helper Methods
        // 아래 불러오기 메서드는 실패를 삼키지 않는다. 화면 진입 때는 LoadTableInfoAsync가 모아서 오류 상태로 보여 준다.
        private async Task LoadCategoriesAsync()
        {
            var categories = await _menuCacheService.GetCategoriesAsync();
            await OnUiThreadAsync(async () =>
            {
                Categories.Clear();
                MenuItems.Clear();
                SelectedCategory = null;
                foreach (var category in categories)
                {
                    Categories.Add(new CategoryViewModel
                    {
                        CategoryId = category.CategoryId,
                        CategoryName = category.CategoryName
                    });
                }

                var first = Categories.FirstOrDefault();
                if (first != null)
                {
                    await SelectCategoryAsync(first);
                }
            });
        }

        private async Task LoadMenuItemsAsync(int categoryId)
        {
            var menuItems = await _menuCacheService.GetMenuItemsByCategoryAsync(categoryId);
            await OnUiThreadAsync(() =>
            {
                MenuItems.Clear();
                foreach (var item in menuItems)
                {
                    MenuItems.Add(new MenuItemViewModel
                    {
                        MenuItemId = item.MenuItemId,
                        ItemName = item.ItemName,
                        Price = item.Price,
                        Description = item.Description ?? string.Empty,
                        IsAvailable = item.IsAvailable
                    });
                }

                SyncTileQuantities();
            });
        }

        private async Task LoadExistingOrderAsync()
        {
            OrderDTO? existingOrder;
            await _dbSemaphore.WaitAsync();
            try
            {
                existingOrder = await _orderService.GetActiveOrderByTableIdAsync(_currentTableId);
            }
            finally
            {
                _dbSemaphore.Release();
            }

            await OnUiThreadAsync(() =>
            {
                ResetOrderState();
                ApplyOrder(existingOrder);
            });
        }

        /// <summary>
        /// 저장된 주문으로 "주방 전송됨"과 "취소됨" 목록을 다시 그린다. 아직 보내지 않은 새 메뉴는 건드리지 않는다.
        /// </summary>
        private void ApplyOrder(OrderDTO? order)
        {
            _currentOrderId = order?.OrderId ?? 0;
            ExistingOrderItems.Clear();
            CancelledOrderItems.Clear();

            foreach (var detail in (order?.OrderDetails ?? new List<OrderDetailDTO>()).OrderBy(d => d.OrderDetailId))
            {
                var isCancelled = detail.Status == nameof(Core.Enums.OrderDetailStatus.Cancelled);
                var orderItem = new OrderItemViewModel
                {
                    OrderDetailId = detail.OrderDetailId,
                    MenuItemId = detail.MenuItemId,
                    MenuItemName = detail.MenuItemName,
                    UnitPrice = detail.UnitPrice,
                    Quantity = detail.Quantity,
                    IsNewItem = false,
                    IsCancelled = isCancelled,
                    CancelReason = isCancelled ? detail.Note ?? string.Empty : string.Empty
                };
                orderItem.UpdateSubTotal();
                (isCancelled ? CancelledOrderItems : ExistingOrderItems).Add(orderItem);
            }

            UpdateTotalAmount();
            RaiseSavedOrderChanged();
        }

        /// <summary>
        /// 화면이 들고 있는 주문 내용을 비운다. 이 화면은 테이블마다 같은 인스턴스를 다시 쓰므로, 새 테이블을
        /// 불러오기 전에 반드시 비워야 직전 테이블의 주문(과 주문 번호)이 남지 않는다.
        /// </summary>
        private void ResetOrderState()
        {
            foreach (var item in NewOrderItems)
            {
                item.PropertyChanged -= OnNewItemChanged;
            }

            NewOrderItems.Clear();
            ExistingOrderItems.Clear();
            CancelledOrderItems.Clear();
            _currentOrderId = 0;
            UpdateTotalAmount();
            RaiseSavedOrderChanged();
        }

        private void RaiseInteractionChanged()
        {
            RaisePropertyChanged(nameof(CanInteract));
            ConfirmOrderCommand.RaiseCanExecuteChanged();
            PaymentCommand.RaiseCanExecuteChanged();
            RetryLoadCommand.RaiseCanExecuteChanged();
            MoreActionsCommand.RaiseCanExecuteChanged();
        }

        private void RaiseSavedOrderChanged()
        {
            RaisePropertyChanged(nameof(HasSavedOrder));
            MoreActionsCommand.RaiseCanExecuteChanged();
        }

        /// <summary>UI 스레드에서 실행한다. 이미 UI 스레드이거나 WPF 앱이 없으면(테스트) 바로 실행한다.</summary>
        private static Task OnUiThreadAsync(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return Task.CompletedTask;
            }

            return dispatcher.InvokeAsync(action).Task;
        }

        private static Task OnUiThreadAsync(Func<Task> action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                return action();
            }

            return dispatcher.InvokeAsync(action).Task.Unwrap();
        }

        private void UpdateTotalAmount()
        {
            ExistingOrderAmount = ExistingOrderItems.Sum(x => x.SubTotal);
            NewOrderAmount = NewOrderItems.Sum(x => x.SubTotal);
            TotalAmount = ExistingOrderAmount + NewOrderAmount;
            SyncTileQuantities();
        }

        /// <summary>
        /// 메뉴 타일의 "담긴 수량" 배지를 새 주문 목록과 맞춘다. 담기·수량 변경·삭제·전송·카테고리 전환 뒤에
        /// 모두 이 함수를 거치므로, 타일만 봐도 무엇을 몇 개 담았는지 알 수 있다.
        /// </summary>
        private void SyncTileQuantities()
        {
            foreach (var tile in MenuItems)
            {
                tile.PendingQuantity = NewOrderItems.FirstOrDefault(i => i.MenuItemId == tile.MenuItemId)?.Quantity ?? 0;
            }
        }

        private void RaiseOrderStateChanged()
        {
            RaisePropertyChanged(nameof(HasExistingItems));
            RaisePropertyChanged(nameof(HasNewItems));
            RaisePropertyChanged(nameof(HasCancelledItems));
            RaisePropertyChanged(nameof(HasNoItems));
            RaisePropertyChanged(nameof(PendingKitchenCount));
            RaisePropertyChanged(nameof(SendButtonText));
            ConfirmOrderCommand.RaiseCanExecuteChanged();
            PaymentCommand.RaiseCanExecuteChanged();
        }
        #endregion

        #region Navigation
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            if (navigationContext.Parameters.ContainsKey("tableId"))
            {
                _currentTableId = navigationContext.Parameters.GetValue<int>("tableId");
                _currentSpaceId = navigationContext.Parameters.ContainsKey("spaceId")
                    ? navigationContext.Parameters.GetValue<int>("spaceId")
                    : 0;
                TableDisplayName = string.Empty;

                // 불러오기가 끝나기 전에도, 실패해도 직전 테이블의 주문이 보이지 않게 먼저 비운다.
                ResetOrderState();
                LoadingTask = LoadTableInfoAsync();
            }
        }

        /// <summary>마지막 화면 진입 때 시작한 불러오기(테스트에서 끝날 때까지 기다릴 때 쓴다).</summary>
        internal Task? LoadingTask { get; private set; }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        /// <summary>
        /// Leaving with unsent items would silently drop them, so ask first.
        /// </summary>
        // Prism의 콜백 방식 API라 async void일 수밖에 없으므로 예외를 여기서 모두 처리한다.
        public async void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback)
        {
            if (!NewOrderItems.Any())
            {
                continuationCallback(true);
                return;
            }

            try
            {
                var leave = await _dialogService.ConfirmAsync(
                    "주방으로 보내지 않은 메뉴가 있습니다",
                    $"담아 둔 메뉴 {PendingKitchenCount}개가 아직 주방으로 전송되지 않았습니다. 화면을 나가면 담은 메뉴가 사라집니다.",
                    "버리고 나가기",
                    "계속 주문",
                    destructive: true);
                continuationCallback(leave);
            }
            catch (Exception ex)
            {
                // 확인 창을 띄우지 못하면 담은 메뉴를 잃지 않도록 화면에 머문다.
                Log.Error(ex, "이탈 확인 실패 - TableId: {TableId}", _currentTableId);
                continuationCallback(false);
            }
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            // 다른 화면으로 이동할 때 보내지 않은 메뉴와 불러온 주문을 모두 비운다.
            ResetOrderState();
        }

        private async Task LoadTableInfoAsync()
        {
            IsLoading = true;
            LoadError = string.Empty;

            // 메뉴 캐시는 별도 스코프의 DbContext를 쓰므로 병렬로 읽고,
            // 테이블·주문 조회는 같은 DbContext를 공유하므로 순서대로 실행한다.
            Exception? failure = null;
            var categoriesTask = LoadCategoriesAsync();
            try
            {
                await LoadTableNameAsync();
                await LoadExistingOrderAsync();
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            try
            {
                await categoriesTask;
            }
            catch (Exception ex)
            {
                failure ??= ex;
            }

            if (failure != null)
            {
                Log.Error(failure, "주문 화면 불러오기 실패 - TableId: {TableId}", _currentTableId);

                // 일부만 불러온 내용으로 주문을 받지 않도록 비우고, 화면에 오류와 다시 시도를 보여 준다.
                ResetOrderState();
                LoadError = "잠시 후 다시 시도해 주세요. 계속 안 되면 테이블 화면으로 돌아가 다시 열어 주세요.";
            }

            IsLoading = false;
        }

        private async Task LoadTableNameAsync()
        {
            await _dbSemaphore.WaitAsync();
            try
            {
                var table = await _unitOfWork.TableRepository.GetByIdAsync(_currentTableId)
                    ?? throw new InvalidOperationException($"테이블(ID {_currentTableId})을 찾을 수 없습니다.");
                TableDisplayName = table.TableName;
                if (_currentSpaceId == 0)
                {
                    _currentSpaceId = table.SpaceId;
                }
            }
            finally
            {
                _dbSemaphore.Release();
            }
        }
        #endregion
    }

    #region Item view models
    public class CategoryViewModel : BindableBase
    {
        private bool _isSelected;

        public int CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }

    public class MenuItemViewModel : BindableBase
    {
        public int MenuItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public string Description { get; set; } = string.Empty;
        private bool _isAvailable = true;

        /// <summary>판매 중이면 true, 품절이면 false. 주문 화면에서 바로 바꿀 수 있어 화면에 알린다.</summary>
        public bool IsAvailable
        {
            get => _isAvailable;
            set
            {
                if (SetProperty(ref _isAvailable, value))
                {
                    RaisePropertyChanged(nameof(SoldOutMenuText));
                }
            }
        }

        /// <summary>길게 눌렀을 때 뜨는 메뉴의 글자.</summary>
        public string SoldOutMenuText => IsAvailable ? "품절로 표시" : "판매 재개";

        public string PriceDisplay => $"{Price:N0}원";

        private int _pendingQuantity;

        /// <summary>새 주문에 담겨 아직 주방으로 보내지 않은 수량(타일 배지).</summary>
        public int PendingQuantity
        {
            get => _pendingQuantity;
            set
            {
                if (SetProperty(ref _pendingQuantity, value))
                {
                    RaisePropertyChanged(nameof(HasPending));
                }
            }
        }

        public bool HasPending => PendingQuantity > 0;
    }

    public class OrderItemViewModel : BindableBase
    {
        public const int MaxQuantity = 99;

        private int _quantity;
        private decimal _subTotal;
        private bool _isNewItem;

        /// <summary>저장된 주문 항목의 ID. 아직 보내지 않은 새 메뉴는 0이다.</summary>
        public int OrderDetailId { get; set; }

        public int MenuItemId { get; set; }
        public string MenuItemName { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }

        /// <summary>주방으로 보낸 뒤 취소한 메뉴인지.</summary>
        public bool IsCancelled { get; set; }

        public string CancelReason { get; set; } = string.Empty;

        public bool IsNewItem
        {
            get => _isNewItem;
            set => SetProperty(ref _isNewItem, value);
        }

        public int Quantity
        {
            get => _quantity;
            set
            {
                SetProperty(ref _quantity, value);
                UpdateSubTotal();
            }
        }

        public decimal SubTotal
        {
            get => _subTotal;
            private set => SetProperty(ref _subTotal, value);
        }

        public string PriceDisplay => $"{UnitPrice:N0}원";
        public string SubTotalDisplay => $"{SubTotal:N0}원";

        public void UpdateSubTotal()
        {
            SubTotal = UnitPrice * Quantity;
            RaisePropertyChanged(nameof(SubTotalDisplay));
        }
    }
    #endregion
}
