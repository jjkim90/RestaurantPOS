using RestaurantPOS.Core.DTOs;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.MenuModule.ViewModels;
using RestaurantPOS.WPF.Modules.MenuModule.Views;

namespace RestaurantPOS.WPF.Modules.MenuModule.Services
{
    /// <summary>Menu editing dialogs on the in-app dialog layer.</summary>
    public class MenuUIService : IMenuUIService
    {
        private readonly IAppDialogService _dialogService;
        private readonly IContainerProvider _containerProvider;

        public MenuUIService(IAppDialogService dialogService, IContainerProvider containerProvider)
        {
            _dialogService = dialogService;
            _containerProvider = containerProvider;
        }

        public async Task<CategoryDto?> ShowCategoryEditDialogAsync(CategoryDto? category = null)
        {
            var viewModel = new CategoryEditDialogViewModel();
            if (category != null)
            {
                viewModel.SetCategory(category);
            }

            return await _dialogService.ShowAsync(new CategoryEditDialog { DataContext = viewModel }) as CategoryDto;
        }

        public async Task<MenuItemDto?> ShowMenuItemEditDialogAsync(MenuItemDto? menuItem = null, int? defaultCategoryId = null)
        {
            var viewModel = _containerProvider.Resolve<MenuItemEditDialogViewModel>();
            await viewModel.LoadCategoriesAsync();
            if (menuItem != null)
            {
                viewModel.SetMenuItem(menuItem);
            }
            else if (defaultCategoryId.HasValue)
            {
                viewModel.CategoryId = defaultCategoryId.Value;
            }

            return await _dialogService.ShowAsync(new MenuItemEditDialog { DataContext = viewModel }) as MenuItemDto;
        }

        public Task<bool> ShowDeleteConfirmationAsync(string itemName, string itemType = "항목")
        {
            return _dialogService.ConfirmAsync(
                $"{itemType}을(를) 삭제할까요?",
                $"'{itemName}' {itemType}을(를) 삭제합니다. 이미 결제된 주문 기록에는 영향을 주지 않습니다.",
                "삭제",
                "취소",
                destructive: true);
        }
    }
}
