using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.MenuModule.Services;
using Serilog;
using System.Collections.ObjectModel;

namespace RestaurantPOS.WPF.Modules.MenuModule.ViewModels
{
    /// <summary>Category and menu maintenance, including a one-tap sold-out toggle.</summary>
    public class MenuManagementViewModel : BindableBase, INavigationAware
    {
        private readonly IMenuManagementService _menuManagementService;
        private readonly IMenuUIService _menuUIService;
        private readonly IAppDialogService _dialogService;
        private readonly IToastService _toastService;
        private readonly ILogger _logger;

        private CategoryDto? _selectedCategory;
        private bool _isLoading;

        public MenuManagementViewModel(
            IMenuManagementService menuManagementService,
            IMenuUIService menuUIService,
            IAppDialogService dialogService,
            IToastService toastService,
            ILogger logger)
        {
            _menuManagementService = menuManagementService;
            _menuUIService = menuUIService;
            _dialogService = dialogService;
            _toastService = toastService;
            _logger = logger;

            AddCategoryCommand = new DelegateCommand(async () => await AddCategoryAsync());
            EditCategoryCommand = new DelegateCommand<CategoryDto>(async c => await EditCategoryAsync(c));
            DeleteCategoryCommand = new DelegateCommand<CategoryDto>(async c => await DeleteCategoryAsync(c));
            AddMenuItemCommand = new DelegateCommand(async () => await AddMenuItemAsync()).ObservesCanExecute(() => CanAddMenuItem);
            EditMenuItemCommand = new DelegateCommand<MenuItemDto>(async m => await EditMenuItemAsync(m));
            DeleteMenuItemCommand = new DelegateCommand<MenuItemDto>(async m => await DeleteMenuItemAsync(m));
            ToggleAvailabilityCommand = new DelegateCommand<MenuItemDto>(async m => await ToggleAvailabilityAsync(m));
        }

        public ObservableCollection<CategoryDto> Categories { get; } = new();
        public ObservableCollection<MenuItemDto> MenuItems { get; } = new();

        public CategoryDto? SelectedCategory
        {
            get => _selectedCategory;
            set
            {
                if (SetProperty(ref _selectedCategory, value))
                {
                    RaisePropertyChanged(nameof(CanAddMenuItem));
                    RaisePropertyChanged(nameof(SelectedCategoryName));
                    _ = LoadMenuItemsAsync();
                }
            }
        }

        public string SelectedCategoryName => SelectedCategory?.CategoryName ?? string.Empty;
        public bool CanAddMenuItem => SelectedCategory != null;
        public bool HasNoCategories => !IsLoading && Categories.Count == 0;
        public bool HasNoMenuItems => SelectedCategory != null && MenuItems.Count == 0;

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                SetProperty(ref _isLoading, value);
                RaisePropertyChanged(nameof(HasNoCategories));
            }
        }

        public DelegateCommand AddCategoryCommand { get; }
        public DelegateCommand<CategoryDto> EditCategoryCommand { get; }
        public DelegateCommand<CategoryDto> DeleteCategoryCommand { get; }
        public DelegateCommand AddMenuItemCommand { get; }
        public DelegateCommand<MenuItemDto> EditMenuItemCommand { get; }
        public DelegateCommand<MenuItemDto> DeleteMenuItemCommand { get; }
        public DelegateCommand<MenuItemDto> ToggleAvailabilityCommand { get; }

        /// <summary>Reloads categories (menu counts change with every edit) and keeps the selection.</summary>
        private async Task LoadCategoriesAsync(int? selectCategoryId = null)
        {
            var keepId = selectCategoryId ?? SelectedCategory?.CategoryId;
            try
            {
                IsLoading = true;
                var categories = await _menuManagementService.GetAllCategoriesAsync();
                Categories.Clear();
                foreach (var category in categories.OrderBy(c => c.DisplayOrder))
                {
                    Categories.Add(category);
                }

                var target = Categories.FirstOrDefault(c => c.CategoryId == keepId) ?? Categories.FirstOrDefault();
                if (ReferenceEquals(target, _selectedCategory))
                {
                    await LoadMenuItemsAsync();
                }
                else
                {
                    SelectedCategory = target;
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "카테고리 로드 실패");
                _toastService.Show("카테고리를 불러오지 못했습니다.", ToastKind.Error);
            }
            finally
            {
                IsLoading = false;
                RaisePropertyChanged(nameof(HasNoCategories));
            }
        }

        private async Task LoadMenuItemsAsync()
        {
            MenuItems.Clear();
            if (SelectedCategory == null)
            {
                RaisePropertyChanged(nameof(HasNoMenuItems));
                return;
            }

            try
            {
                var menuItems = await _menuManagementService.GetMenuItemsByCategoryAsync(SelectedCategory.CategoryId);
                MenuItems.Clear();
                foreach (var menuItem in menuItems)
                {
                    MenuItems.Add(menuItem);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "메뉴 로드 실패 - Category: {CategoryName}", SelectedCategory?.CategoryName);
                _toastService.Show("메뉴를 불러오지 못했습니다.", ToastKind.Error);
            }
            finally
            {
                RaisePropertyChanged(nameof(HasNoMenuItems));
            }
        }

        private async Task AddCategoryAsync()
        {
            var newCategory = await _menuUIService.ShowCategoryEditDialogAsync();
            if (newCategory == null)
            {
                return;
            }

            await RunAsync("카테고리를 추가하지 못했습니다", async () =>
            {
                var created = await _menuManagementService.CreateCategoryAsync(newCategory);
                await LoadCategoriesAsync(created.CategoryId);
                _toastService.Show($"'{created.CategoryName}' 카테고리를 추가했습니다.");
            });
        }

        private async Task EditCategoryAsync(CategoryDto? category)
        {
            if (category == null)
            {
                return;
            }

            var edited = await _menuUIService.ShowCategoryEditDialogAsync(category);
            if (edited == null)
            {
                return;
            }

            await RunAsync("카테고리를 수정하지 못했습니다", async () =>
            {
                var updated = await _menuManagementService.UpdateCategoryAsync(edited);
                await LoadCategoriesAsync(updated.CategoryId);
                _toastService.Show("카테고리를 수정했습니다.");
            });
        }

        private async Task DeleteCategoryAsync(CategoryDto? category)
        {
            if (category == null)
            {
                return;
            }

            if (category.MenuItemCount > 0)
            {
                await _dialogService.AlertAsync(
                    "메뉴가 있는 카테고리입니다",
                    $"'{category.CategoryName}'에 메뉴 {category.MenuItemCount}개가 있습니다. 메뉴를 먼저 옮기거나 삭제한 뒤 카테고리를 삭제하세요.",
                    DialogTone.Warning);
                return;
            }

            if (!await _menuUIService.ShowDeleteConfirmationAsync(category.CategoryName, "카테고리"))
            {
                return;
            }

            await RunAsync("카테고리를 삭제하지 못했습니다", async () =>
            {
                await _menuManagementService.DeleteCategoryAsync(category.CategoryId);
                await LoadCategoriesAsync(SelectedCategory?.CategoryId == category.CategoryId ? null : SelectedCategory?.CategoryId);
                _toastService.Show($"'{category.CategoryName}' 카테고리를 삭제했습니다.");
            });
        }

        private async Task AddMenuItemAsync()
        {
            if (SelectedCategory == null)
            {
                return;
            }

            var newMenuItem = await _menuUIService.ShowMenuItemEditDialogAsync(defaultCategoryId: SelectedCategory.CategoryId);
            if (newMenuItem == null)
            {
                return;
            }

            await RunAsync("메뉴를 추가하지 못했습니다", async () =>
            {
                var created = await _menuManagementService.CreateMenuItemAsync(newMenuItem);
                await LoadCategoriesAsync(created.CategoryId);
                _toastService.Show($"'{created.ItemName}' 메뉴를 추가했습니다.");
            });
        }

        private async Task EditMenuItemAsync(MenuItemDto? menuItem)
        {
            if (menuItem == null)
            {
                return;
            }

            var edited = await _menuUIService.ShowMenuItemEditDialogAsync(menuItem);
            if (edited == null)
            {
                return;
            }

            await RunAsync("메뉴를 수정하지 못했습니다", async () =>
            {
                var updated = await _menuManagementService.UpdateMenuItemAsync(edited);
                await LoadCategoriesAsync(updated.CategoryId);
                _toastService.Show("메뉴를 수정했습니다.");
            });
        }

        private async Task DeleteMenuItemAsync(MenuItemDto? menuItem)
        {
            if (menuItem == null || !await _menuUIService.ShowDeleteConfirmationAsync(menuItem.ItemName, "메뉴"))
            {
                return;
            }

            await RunAsync("메뉴를 삭제하지 못했습니다", async () =>
            {
                await _menuManagementService.DeleteMenuItemAsync(menuItem.MenuItemId);
                await LoadCategoriesAsync(menuItem.CategoryId);
                _toastService.Show($"'{menuItem.ItemName}' 메뉴를 삭제했습니다.");
            });
        }

        /// <summary>Marks a menu as sold out (or back on sale) without opening the edit form.</summary>
        private async Task ToggleAvailabilityAsync(MenuItemDto? menuItem)
        {
            if (menuItem == null)
            {
                return;
            }

            await RunAsync("판매 상태를 바꾸지 못했습니다", async () =>
            {
                var toggled = new MenuItemDto
                {
                    MenuItemId = menuItem.MenuItemId,
                    CategoryId = menuItem.CategoryId,
                    ItemName = menuItem.ItemName,
                    Price = menuItem.Price,
                    Description = menuItem.Description,
                    IsAvailable = !menuItem.IsAvailable
                };
                await _menuManagementService.UpdateMenuItemAsync(toggled);
                _toastService.Show(toggled.IsAvailable ? $"'{menuItem.ItemName}' 판매를 다시 시작했습니다." : $"'{menuItem.ItemName}'을(를) 품절로 표시했습니다.",
                    toggled.IsAvailable ? ToastKind.Success : ToastKind.Warning);
            });

            // 저장에 실패해도 다시 불러와, 스위치가 저장된 상태와 다르게 남지 않게 한다.
            await LoadMenuItemsAsync();
        }

        private async Task RunAsync(string failureTitle, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, failureTitle);
                await _dialogService.AlertAsync(failureTitle, ex.Message, DialogTone.Danger);
            }
        }

        public void OnNavigatedTo(NavigationContext navigationContext) => _ = LoadCategoriesAsync();

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
    }
}
