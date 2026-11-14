using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using System.Collections.ObjectModel;

namespace RestaurantPOS.WPF.Modules.MenuModule.ViewModels
{
    /// <summary>Add/edit menu item form shown in the in-app dialog layer. Closes with a MenuItemDto or null.</summary>
    public class MenuItemEditDialogViewModel : BindableBase, IDialogContent
    {
        private readonly IMenuManagementService _menuManagementService;
        private int _menuItemId;
        private int _categoryId;
        private string _itemName = string.Empty;
        private decimal _price = 1000;
        private string? _description;
        private bool _isAvailable = true;
        private bool _isEditMode;

        public MenuItemEditDialogViewModel(IMenuManagementService menuManagementService)
        {
            _menuManagementService = menuManagementService;
            SaveCommand = new DelegateCommand(Save, CanSave)
                .ObservesProperty(() => ItemName)
                .ObservesProperty(() => Price)
                .ObservesProperty(() => CategoryId);
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public ObservableCollection<CategoryDto> Categories { get; } = new();

        public int CategoryId
        {
            get => _categoryId;
            set => SetProperty(ref _categoryId, value);
        }

        public string ItemName
        {
            get => _itemName;
            set => SetProperty(ref _itemName, value);
        }

        public decimal Price
        {
            get => _price;
            set
            {
                SetProperty(ref _price, value);
                RaisePropertyChanged(nameof(PriceInput));
            }
        }

        /// <summary>NumberBox works with double?; prices are whole won.</summary>
        public double? PriceInput
        {
            get => (double)Price;
            set => Price = (decimal)Math.Max(0, Math.Round(value ?? 0));
        }

        public string? Description
        {
            get => _description;
            set => SetProperty(ref _description, value);
        }

        public bool IsAvailable
        {
            get => _isAvailable;
            set => SetProperty(ref _isAvailable, value);
        }

        public bool IsEditMode
        {
            get => _isEditMode;
            private set
            {
                SetProperty(ref _isEditMode, value);
                RaisePropertyChanged(nameof(Title));
            }
        }

        public string Title => IsEditMode ? "메뉴 수정" : "메뉴 추가";

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public void SetMenuItem(MenuItemDto menuItem)
        {
            _menuItemId = menuItem.MenuItemId;
            CategoryId = menuItem.CategoryId;
            ItemName = menuItem.ItemName;
            Price = menuItem.Price;
            Description = menuItem.Description;
            IsAvailable = menuItem.IsAvailable;
            IsEditMode = true;
        }

        public MenuItemDto GetMenuItem() => new()
        {
            MenuItemId = _menuItemId,
            CategoryId = CategoryId,
            ItemName = ItemName.Trim(),
            Price = Price,
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            IsAvailable = IsAvailable
        };

        public async Task LoadCategoriesAsync()
        {
            var categories = await _menuManagementService.GetAllCategoriesAsync();
            Categories.Clear();
            foreach (var category in categories)
            {
                Categories.Add(category);
            }

            if (CategoryId == 0 && Categories.Any())
            {
                CategoryId = Categories.First().CategoryId;
            }
        }

        private bool CanSave() => !string.IsNullOrWhiteSpace(ItemName) && Price >= 0 && CategoryId > 0;

        private void Save() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(GetMenuItem()));
    }
}
