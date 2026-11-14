using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Modules.TableModule.ViewModels
{
    /// <summary>Add/edit hall form on the in-app dialog layer. Closes with itself on save, null on cancel.</summary>
    public class SpaceEditDialogViewModel : BindableBase, IDialogContent
    {
        private string _title = "홀 추가";
        private string _spaceName = string.Empty;
        private bool _isActive = true;

        public SpaceEditDialogViewModel()
        {
            SaveCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(this)), CanSave);
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public string SpaceName
        {
            get => _spaceName;
            set
            {
                SetProperty(ref _spaceName, value);
                SaveCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public void Initialize(SpaceViewModel? space = null)
        {
            Title = space != null ? "홀 수정" : "홀 추가";
            SpaceName = space?.SpaceName ?? string.Empty;
            IsActive = space?.IsActive ?? true;
        }

        private bool CanSave() => !string.IsNullOrWhiteSpace(SpaceName);
    }
}
