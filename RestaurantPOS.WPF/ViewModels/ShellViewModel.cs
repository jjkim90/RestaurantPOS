using System.Globalization;
using System.Windows.Threading;

namespace RestaurantPOS.WPF.ViewModels
{
    public enum ShellSection
    {
        Tables,
        Order,
        PaymentHistory,
        Settings
    }

    /// <summary>
    /// State for the window chrome: app bar navigation, clock and full screen mode.
    /// </summary>
    public class ShellViewModel : BindableBase
    {
        private const string MainRegion = "MainRegion";
        private static readonly CultureInfo Korean = new("ko-KR");

        private readonly IRegionManager _regionManager;
        private readonly DispatcherTimer _clock;
        private ShellSection _currentSection = ShellSection.Tables;
        private string _timeText = string.Empty;
        private string _dateText = string.Empty;
        private bool _isFullScreen;

        public ShellViewModel(IRegionManager regionManager)
        {
            _regionManager = regionManager;

            NavigateTablesCommand = new DelegateCommand(() => Navigate("TableManagementView"));
            NavigatePaymentHistoryCommand = new DelegateCommand(() => Navigate("PaymentHistoryView"));
            NavigateSettingsCommand = new DelegateCommand(() => Navigate("SettingsView"));
            ToggleFullScreenCommand = new DelegateCommand(() => IsFullScreen = !IsFullScreen);

            UpdateClock();
            _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clock.Tick += (_, _) => UpdateClock();
            _clock.Start();
        }

        public DelegateCommand NavigateTablesCommand { get; }
        public DelegateCommand NavigatePaymentHistoryCommand { get; }
        public DelegateCommand NavigateSettingsCommand { get; }
        public DelegateCommand ToggleFullScreenCommand { get; }

        public string TimeText
        {
            get => _timeText;
            private set => SetProperty(ref _timeText, value);
        }

        public string DateText
        {
            get => _dateText;
            private set => SetProperty(ref _dateText, value);
        }

        public bool IsFullScreen
        {
            get => _isFullScreen;
            set => SetProperty(ref _isFullScreen, value);
        }

        public ShellSection CurrentSection
        {
            get => _currentSection;
            private set
            {
                if (SetProperty(ref _currentSection, value))
                {
                    RaisePropertyChanged(nameof(SectionTitle));
                    RaisePropertyChanged(nameof(IsTablesActive));
                    RaisePropertyChanged(nameof(IsPaymentHistoryActive));
                    RaisePropertyChanged(nameof(IsSettingsActive));
                }
            }
        }

        public string SectionTitle => CurrentSection switch
        {
            ShellSection.Order => "주문",
            ShellSection.PaymentHistory => "결제 내역",
            ShellSection.Settings => "설정",
            _ => "테이블"
        };

        // The order screen belongs to the tables workflow, so the tables tab stays highlighted.
        public bool IsTablesActive => CurrentSection is ShellSection.Tables or ShellSection.Order;
        public bool IsPaymentHistoryActive => CurrentSection == ShellSection.PaymentHistory;
        public bool IsSettingsActive => CurrentSection == ShellSection.Settings;

        /// <summary>
        /// Follows navigation in the main region so the app bar reflects the visible screen.
        /// </summary>
        public void AttachToRegion(IRegion region)
        {
            region.NavigationService.Navigated += (_, e) => CurrentSection = ToSection(e.Uri.OriginalString);
        }

        private static ShellSection ToSection(string viewName)
        {
            var name = viewName.Split('?')[0];
            return name switch
            {
                "OrderManagementView" => ShellSection.Order,
                "PaymentHistoryView" => ShellSection.PaymentHistory,
                "SettingsView" => ShellSection.Settings,
                _ => ShellSection.Tables
            };
        }

        private void Navigate(string viewName) => _regionManager.RequestNavigate(MainRegion, viewName);

        private void UpdateClock()
        {
            var now = DateTime.Now;
            TimeText = now.ToString("HH:mm", Korean);
            DateText = now.ToString("M월 d일 (ddd)", Korean);
        }
    }
}
