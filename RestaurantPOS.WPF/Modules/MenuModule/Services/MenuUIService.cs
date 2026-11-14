using RestaurantPOS.Core.DTOs;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.MenuModule.ViewModels;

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

            return await _dialogService.ShowAsync(viewModel) as CategoryDto;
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

            return await _dialogService.ShowAsync(viewModel) as MenuItemDto;
        }

        public Task<bool> ShowDeleteConfirmationAsync(string itemName, string itemType = "항목")
        {
            var particle = ObjectParticle(itemType);
            return _dialogService.ConfirmAsync(
                $"{itemType}{particle} 삭제할까요?",
                $"'{itemName}' {itemType}{particle} 삭제합니다. 이미 결제된 주문 기록에는 영향을 주지 않습니다.",
                "삭제",
                "취소",
                destructive: true);
        }

        /// <summary>정해진 단어(카테고리, 메뉴 등) 뒤의 목적격 조사. 마지막 글자에 받침이 있으면 "을", 없으면 "를".</summary>
        private static string ObjectParticle(string word)
        {
            var last = word.Length > 0 ? word[^1] : ' ';
            return last is >= '가' and <= '힣' && (last - '가') % 28 != 0 ? "을" : "를";
        }
    }
}
