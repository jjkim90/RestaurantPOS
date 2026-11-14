using RestaurantPOS.Core.DTOs;
using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Modules.MenuModule.ViewModels
{
    /// <summary>Add/edit category form shown in the in-app dialog layer. Closes with a CategoryDto or null.</summary>
    public class CategoryEditDialogViewModel : BindableBase, IDialogContent
    {
        private int _categoryId;
        private string _categoryName = string.Empty;
        private int _displayOrder;
        private bool _isActive = true;
        private bool _isEditMode;

        public CategoryEditDialogViewModel()
        {
            SaveCommand = new DelegateCommand(Save, CanSave).ObservesProperty(() => CategoryName);
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string CategoryName
        {
            get => _categoryName;
            set => SetProperty(ref _categoryName, value);
        }

        public int DisplayOrder
        {
            get => _displayOrder;
            set
            {
                SetProperty(ref _displayOrder, value);
                RaisePropertyChanged(nameof(DisplayOrderInput));
            }
        }

        /// <summary>NumberBox works with double?; keeps DisplayOrder as a whole number.</summary>
        public double? DisplayOrderInput
        {
            get => DisplayOrder;
            set => DisplayOrder = (int)Math.Max(0, Math.Round(value ?? 0));
        }

        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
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

        public string Title => IsEditMode ? "카테고리 수정" : "카테고리 추가";

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public void SetCategory(CategoryDto category)
        {
            _categoryId = category.CategoryId;
            CategoryName = category.CategoryName;
            DisplayOrder = category.DisplayOrder;
            IsActive = category.IsActive;
            IsEditMode = true;
        }

        public CategoryDto GetCategory() => new()
        {
            CategoryId = _categoryId,
            CategoryName = CategoryName.Trim(),
            DisplayOrder = DisplayOrder,
            IsActive = IsActive
        };

        private bool CanSave() => !string.IsNullOrWhiteSpace(CategoryName);

        private void Save() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(GetCategory()));
    }
}
