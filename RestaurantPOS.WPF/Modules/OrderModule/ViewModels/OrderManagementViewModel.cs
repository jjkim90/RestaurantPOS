using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.OrderModule.Views;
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
        private readonly IUnitOfWork _unitOfWork;
        private readonly IRegionManager _regionManager;
        private readonly IMenuCacheService _menuCacheService;
        private readonly IOrderService _orderService;
        private readonly IPrintService _printService;
        private readonly IContainerProvider _containerProvider;
        private readonly IAppDialogService _dialogService;
        private readonly IToastService _toastService;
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

        public OrderManagementViewModel(
            IUnitOfWork unitOfWork,
            IRegionManager regionManager,
            IMenuCacheService menuCacheService,
            IOrderService orderService,
            IPrintService printService,
            IContainerProvider containerProvider,
            IAppDialogService dialogService,
            IToastService toastService)
        {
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

            BackToTableCommand = new DelegateCommand(OnBackToTable);
            CategoryClickCommand = new DelegateCommand<CategoryViewModel>(async category => await OnCategoryClickAsync(category));
            MenuItemClickCommand = new DelegateCommand<MenuItemViewModel>(OnMenuItemClick);
            RemoveOrderItemCommand = new DelegateCommand<OrderItemViewModel>(OnRemoveOrderItem);
            ConfirmOrderCommand = new DelegateCommand(async () => await ConfirmOrderAsync(), CanConfirmOrder);
            PaymentCommand = new DelegateCommand(OnPayment, CanPayment);
            IncreaseQuantityCommand = new DelegateCommand<OrderItemViewModel>(OnIncreaseQuantity);
            DecreaseQuantityCommand = new DelegateCommand<OrderItemViewModel>(OnDecreaseQuantity);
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
        public bool HasNoItems => !HasExistingItems && !HasNewItems;

        /// <summary>Total quantity waiting to be sent to the kitchen.</summary>
        public int PendingKitchenCount => NewOrderItems.Sum(i => i.Quantity);

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    ConfirmOrderCommand.RaiseCanExecuteChanged();
                    PaymentCommand.RaiseCanExecuteChanged();
                }
            }
        }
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
            if (menuItem == null)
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

        private void OnNewItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(OrderItemViewModel.SubTotal))
            {
                UpdateTotalAmount();
                RaisePropertyChanged(nameof(PendingKitchenCount));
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
        private async Task<bool> ConfirmOrderAsync()
        {
            if (!NewOrderItems.Any() || IsBusy)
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

                // 새 항목만 주방으로 전송(확정). 주방 출력은 OrderService에서 처리.
                await _orderService.ConfirmPendingItemsAsync(_currentOrderId);

                foreach (var item in NewOrderItems.ToList())
                {
                    item.PropertyChanged -= OnNewItemChanged;
                    item.IsNewItem = false;
                    ExistingOrderItems.Add(item);
                }
                NewOrderItems.Clear();
                UpdateTotalAmount();

                var message = isFirstOrder
                    ? $"주문 {updatedOrder.OrderNumber}을(를) 주방으로 보냈습니다. (메뉴 {sentCount}개)"
                    : $"추가 메뉴 {sentCount}개를 주방으로 보냈습니다.";
                _toastService.Show(message, ToastKind.Success);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "주문 확정 실패 - TableId: {TableId}, OrderId: {OrderId}", _currentTableId, _currentOrderId);
                await _dialogService.AlertAsync("주문을 확정하지 못했습니다", ex.Message, DialogTone.Danger);
                return false;
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async void OnPayment()
        {
            try
            {
                // 새 주문 항목이 있으면 먼저 확정
                if (NewOrderItems.Any())
                {
                    var result = System.Windows.MessageBox.Show(
                        "확정되지 않은 주문이 있습니다. 먼저 주문을 확정하시겠습니까?",
                        "주문 확정",
                        System.Windows.MessageBoxButton.YesNo,
                        System.Windows.MessageBoxImage.Question);

                    if (result == System.Windows.MessageBoxResult.Yes)
                    {
                        await ConfirmOrderAsync();
                        return;
                    }
                }

                // 결제할 주문이 없는지 확인
                if (_currentOrderId == 0 || !ExistingOrderItems.Any())
                {
                    System.Windows.MessageBox.Show("결제할 주문이 없습니다.", "알림",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }

                // 최신 주문 정보 조회
                var currentOrder = await _orderService.GetOrderWithDetailsAsync(_currentOrderId);
                if (currentOrder == null)
                {
                    System.Windows.MessageBox.Show("주문 정보를 찾을 수 없습니다.", "오류",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    return;
                }

                // 결제 다이얼로그 표시
                var paymentViewModel = _containerProvider.Resolve<PaymentViewModel>();
                paymentViewModel.Order = currentOrder;
                var paymentDialog = new PaymentDialog { DataContext = paymentViewModel };

                bool paymentProcessed = false;
                string paymentMethod = "";
                string? paymentKey = null;
                string? transactionId = null;

                paymentViewModel.PaymentCompleted += (s, args) =>
                {
                    if (args.IsSuccess)
                    {
                        paymentProcessed = true;
                        paymentMethod = args.PaymentMethod;
                        paymentKey = args.PaymentKey;
                        transactionId = args.TransactionId;
                    }
                    paymentDialog.Close();
                };

                paymentViewModel.PaymentCancelled += (s, e) =>
                {
                    paymentDialog.Close();
                };

                paymentDialog.ShowDialog();

                if (paymentProcessed)
                {
                    Log.Information("결제 완료 이벤트 수신 - OrderId: {OrderId}, PaymentMethod: {PaymentMethod}, PaymentKey: {PaymentKey}, TransactionId: {TransactionId}",
                        _currentOrderId, paymentMethod, paymentKey, transactionId);

                    // 결제 처리
                    var completedOrder = await _orderService.ProcessPaymentAsync(_currentOrderId, paymentMethod, paymentKey, transactionId);

                    // UI 초기화
                    ExistingOrderItems.Clear();
                    NewOrderItems.Clear();
                    UpdateTotalAmount();
                    _currentOrderId = 0;

                    System.Windows.MessageBox.Show(
                        $"주문번호 {completedOrder.OrderNumber}의 결제가 완료되었습니다.\n결제방법: {paymentMethod}",
                        "결제 완료",
                        System.Windows.MessageBoxButton.OK,
                        System.Windows.MessageBoxImage.Information);

                    // 영수증 출력
                    var printResult = await _printService.PrintReceiptAsync(completedOrder);
                    if (!printResult)
                    {
                        var retryResult = System.Windows.MessageBox.Show(
                            "영수증 출력에 실패했습니다. 다시 시도하시겠습니까?",
                            "출력 실패",
                            System.Windows.MessageBoxButton.YesNo,
                            System.Windows.MessageBoxImage.Warning);

                        if (retryResult == System.Windows.MessageBoxResult.Yes)
                        {
                            await _printService.PrintReceiptAsync(completedOrder);
                        }
                    }

                    NavigateToTables();
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제 처리 중 오류 - CurrentOrderId: {OrderId}", _currentOrderId);
                System.Windows.MessageBox.Show($"결제 처리 중 오류가 발생했습니다: {ex.Message}", "오류",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private bool CanConfirmOrder() => NewOrderItems.Any() && !IsBusy;
        private bool CanPayment() => (ExistingOrderItems.Any() || NewOrderItems.Any()) && !IsBusy;
        #endregion

        #region Helper Methods
        private async Task LoadCategoriesAsync()
        {
            try
            {
                var categories = await _menuCacheService.GetCategoriesAsync();
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                {
                    Categories.Clear();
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
                        await OnCategoryClickAsync(first);
                    }
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "카테고리 로드 실패");
            }
        }

        private async Task LoadMenuItemsAsync(int categoryId)
        {
            try
            {
                var menuItems = await _menuCacheService.GetMenuItemsByCategoryAsync(categoryId);
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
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
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "메뉴 로드 실패 - CategoryId: {CategoryId}", categoryId);
            }
        }

        private async Task LoadExistingOrderAsync()
        {
            try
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

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    ExistingOrderItems.Clear();
                    NewOrderItems.Clear();
                    _currentOrderId = existingOrder?.OrderId ?? 0;

                    foreach (var detail in existingOrder?.OrderDetails ?? Enumerable.Empty<OrderDetailDTO>())
                    {
                        var orderItem = new OrderItemViewModel
                        {
                            MenuItemId = detail.MenuItemId,
                            MenuItemName = detail.MenuItemName,
                            UnitPrice = detail.UnitPrice,
                            Quantity = detail.Quantity,
                            IsNewItem = false
                        };
                        orderItem.UpdateSubTotal();
                        ExistingOrderItems.Add(orderItem);
                    }

                    UpdateTotalAmount();
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "기존 주문 로드 실패 - TableId: {TableId}", _currentTableId);
            }
        }

        private void UpdateTotalAmount()
        {
            ExistingOrderAmount = ExistingOrderItems.Sum(x => x.SubTotal);
            NewOrderAmount = NewOrderItems.Sum(x => x.SubTotal);
            TotalAmount = ExistingOrderAmount + NewOrderAmount;
        }

        private void RaiseOrderStateChanged()
        {
            RaisePropertyChanged(nameof(HasExistingItems));
            RaisePropertyChanged(nameof(HasNewItems));
            RaisePropertyChanged(nameof(HasNoItems));
            RaisePropertyChanged(nameof(PendingKitchenCount));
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
                _ = LoadTableInfoAsync();
            }
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        /// <summary>
        /// Leaving with unsent items would silently drop them, so ask first.
        /// </summary>
        public async void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback)
        {
            if (!NewOrderItems.Any())
            {
                continuationCallback(true);
                return;
            }

            var leave = await _dialogService.ConfirmAsync(
                "주방으로 보내지 않은 메뉴가 있습니다",
                $"담아 둔 메뉴 {PendingKitchenCount}개가 아직 주방으로 전송되지 않았습니다. 화면을 나가면 담은 메뉴가 사라집니다.",
                "버리고 나가기",
                "계속 주문",
                destructive: true);
            continuationCallback(leave);
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            // 다른 화면으로 이동할 때 미확정 주문 초기화
            foreach (var item in NewOrderItems)
            {
                item.PropertyChanged -= OnNewItemChanged;
            }
            NewOrderItems.Clear();
            UpdateTotalAmount();
        }

        private async Task LoadTableInfoAsync()
        {
            // 메뉴 캐시는 별도 스코프의 DbContext를 쓰므로 병렬로 읽고,
            // 테이블·주문 조회는 같은 DbContext를 공유하므로 순서대로 실행한다.
            var categoriesTask = LoadCategoriesAsync();
            await LoadTableNameAsync();
            await LoadExistingOrderAsync();
            await categoriesTask;
        }

        private async Task LoadTableNameAsync()
        {
            await _dbSemaphore.WaitAsync();
            try
            {
                var table = await _unitOfWork.TableRepository.GetByIdAsync(_currentTableId);
                if (table != null)
                {
                    TableDisplayName = table.TableName;
                    if (_currentSpaceId == 0)
                    {
                        _currentSpaceId = table.SpaceId;
                    }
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
        public bool IsAvailable { get; set; } = true;
        public string PriceDisplay => $"{Price:N0}원";
    }

    public class OrderItemViewModel : BindableBase
    {
        public const int MaxQuantity = 99;

        private int _quantity;
        private decimal _subTotal;
        private bool _isNewItem;

        public int MenuItemId { get; set; }
        public string MenuItemName { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }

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
