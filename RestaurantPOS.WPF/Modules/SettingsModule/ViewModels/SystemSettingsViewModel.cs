using System.Reflection;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.Core.Time;
using RestaurantPOS.Data.Context;
using RestaurantPOS.WPF.Infrastructure.Data;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Theming;
using Serilog;

namespace RestaurantPOS.WPF.Modules.SettingsModule.ViewModels
{
    /// <summary>System settings: screen theme, print mode, demo data and app information.</summary>
    public class SystemSettingsViewModel : BindableBase, INavigationAware
    {
        private readonly IThemeService _themeService;
        private readonly IUserPreferences _preferences;
        private readonly IToastService _toastService;
        private readonly IPrintService _printService;
        private readonly IAppDialogService _dialogService;
        private readonly IDemoDataService _demoDataService;
        private readonly IRegionManager _regionManager;
        private bool _isResetting;
        private string _storeName;
        private string _storePhone;

        public SystemSettingsViewModel(
            IThemeService themeService,
            IUserPreferences preferences,
            IToastService toastService,
            IPrintService printService,
            IAppDialogService dialogService,
            IDemoDataService demoDataService,
            IRegionManager regionManager,
            DatabaseTarget database,
            ICardPaymentUi cardPayment)
        {
            _themeService = themeService;
            _preferences = preferences;
            _toastService = toastService;
            _printService = printService;
            _dialogService = dialogService;
            _demoDataService = demoDataService;
            _regionManager = regionManager;
            DatabaseDescription = $"{(database.IsSqlite ? "SQLite" : "SQL Server")} · {ShortenLocalAppData(database.Location)}";
            PaymentDescription = cardPayment.IsDemo ? "데모 결제 (실제 승인 없음)" : cardPayment.TestNotice ?? cardPayment.ProviderName;
            _storeName = printService.StoreName;
            _storePhone = printService.StorePhone;
            SaveStoreInfoCommand = new DelegateCommand(SaveStoreInfo, CanSaveStoreInfo);
            SelectThemeCommand = new DelegateCommand<string>(OnSelectTheme);
            SelectPrintModeCommand = new DelegateCommand<string>(OnSelectPrintMode);
            ResetDemoDataCommand = new DelegateCommand(async () => await ResetDemoDataAsync(), () => !IsResetting);
            CutoffOptions = Enumerable.Range(0, BusinessDay.MaxCutoffHour + 1)
                .Select(hour => new CutoffOption(hour, $"{hour:D2}:00"))
                .ToList();
            ElapsedAlertOptions = new[] { 0, 20, 30, 45, 60 }
                .Select(minutes => new ElapsedAlertOption(minutes, minutes == 0 ? "끄기" : $"{minutes}분 · {minutes * 2}분"))
                .ToList();
        }

        /// <summary>테이블 카드의 경과 시간 색 기준(주황 · 빨강). 식사 시간이 긴 매장은 늘리거나 끈다.</summary>
        public IReadOnlyList<ElapsedAlertOption> ElapsedAlertOptions { get; }

        public ElapsedAlertOption? SelectedElapsedAlert
        {
            get => ElapsedAlertOptions.FirstOrDefault(o => o.WarningMinutes == _preferences.ElapsedWarningMinutes);
            set
            {
                if (value == null || value.WarningMinutes == _preferences.ElapsedWarningMinutes)
                {
                    return;
                }

                _preferences.ElapsedWarningMinutes = value.WarningMinutes;
                _preferences.Save();
                RaisePropertyChanged();
                _toastService.Show(value.WarningMinutes == 0
                    ? "경과 시간 색 알림을 껐습니다."
                    : $"경과 시간이 {value.WarningMinutes}분이면 주황, {value.WarningMinutes * 2}분이면 빨강으로 표시합니다.", ToastKind.Info);
            }
        }

        /// <summary>영수증 머리에 찍는 매장 이름.</summary>
        public string StoreName
        {
            get => _storeName;
            set
            {
                if (SetProperty(ref _storeName, value ?? string.Empty))
                {
                    SaveStoreInfoCommand.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>영수증 머리에 찍는 전화번호. 비우면 찍지 않는다.</summary>
        public string StorePhone
        {
            get => _storePhone;
            set
            {
                if (SetProperty(ref _storePhone, value ?? string.Empty))
                {
                    SaveStoreInfoCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public DelegateCommand SaveStoreInfoCommand { get; }

        // 이름이 있고, 저장된 값과 달라졌을 때만 저장할 수 있다.
        private bool CanSaveStoreInfo() =>
            !string.IsNullOrWhiteSpace(StoreName) &&
            (StoreName.Trim() != _printService.StoreName || StorePhone.Trim() != _printService.StorePhone);

        private void SaveStoreInfo()
        {
            if (!CanSaveStoreInfo())
            {
                return;
            }

            var name = StoreName.Trim();
            var phone = StorePhone.Trim();
            _preferences.StoreName = name;
            _preferences.StorePhone = phone;
            _preferences.Save();
            _printService.StoreName = name;
            _printService.StorePhone = phone;
            StoreName = name;
            StorePhone = phone;
            SaveStoreInfoCommand.RaiseCanExecuteChanged();
            _toastService.Show("매장 정보를 저장했습니다. 다음 영수증부터 찍힙니다.", ToastKind.Success);
        }

        /// <summary>영업일 마감 시각으로 고를 수 있는 값(00:00~06:00).</summary>
        public IReadOnlyList<CutoffOption> CutoffOptions { get; }

        public CutoffOption? SelectedCutoff
        {
            get => CutoffOptions.FirstOrDefault(o => o.Hour == _preferences.BusinessDayCutoffHour);
            set
            {
                if (value == null || value.Hour == _preferences.BusinessDayCutoffHour)
                {
                    return;
                }

                _preferences.BusinessDayCutoffHour = value.Hour;
                _preferences.Save();
                RaisePropertyChanged();
                _toastService.Show($"영업일 마감 시각을 {value.Label}으로 바꿨습니다. 오늘 매출과 결제 내역에 바로 적용됩니다.", ToastKind.Info);
            }
        }

        public DelegateCommand<string> SelectThemeCommand { get; }
        public DelegateCommand<string> SelectPrintModeCommand { get; }
        public DelegateCommand ResetDemoDataCommand { get; }

        public bool IsResetting
        {
            get => _isResetting;
            private set
            {
                if (SetProperty(ref _isResetting, value))
                {
                    ResetDemoDataCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public string DatabaseDescription { get; }
        public string PaymentDescription { get; }

        public bool IsLightTheme => _themeService.Current == AppTheme.Light;
        public bool IsDarkTheme => _themeService.Current == AppTheme.Dark;

        public bool IsPrintPreview => _printService.Mode == PrintMode.Preview;
        public bool IsPrintPrinter => _printService.Mode == PrintMode.Printer;
        public bool IsPrintOff => _printService.Mode == PrintMode.Off;

        public string AppVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "-";
        public string RuntimeVersion => $".NET {Environment.Version}";

        private void OnSelectTheme(string? themeName)
        {
            if (!Enum.TryParse<AppTheme>(themeName, out var theme) || theme == _themeService.Current)
            {
                return;
            }

            _themeService.Apply(theme);
            _preferences.Theme = theme;
            _preferences.Save();
            RaisePropertyChanged(nameof(IsLightTheme));
            RaisePropertyChanged(nameof(IsDarkTheme));
            _toastService.Show(theme == AppTheme.Dark ? "다크 테마로 바꿨습니다." : "라이트 테마로 바꿨습니다.", ToastKind.Info);
        }

        private void OnSelectPrintMode(string? modeName)
        {
            if (!Enum.TryParse<PrintMode>(modeName, out var mode) || mode == _printService.Mode)
            {
                return;
            }

            _printService.Mode = mode;
            _preferences.PrintMode = mode;
            _preferences.Save();
            RaisePrintModeChanged();
            _toastService.Show(mode switch
            {
                PrintMode.Printer => "영수증과 주방 주문서를 기본 프린터로 출력합니다.",
                PrintMode.Off => "영수증과 주방 주문서를 출력하지 않습니다.",
                _ => "영수증과 주방 주문서를 화면 미리보기로 보여 줍니다."
            }, ToastKind.Info);
        }

        private async Task ResetDemoDataAsync()
        {
            var confirmed = await _dialogService.ConfirmAsync(
                "데모 데이터로 초기화할까요?",
                "주문·결제 내역과 메뉴·테이블 설정을 모두 지우고 예시 데이터로 다시 채웁니다. 지운 데이터는 되돌릴 수 없습니다.",
                "초기화",
                "취소",
                destructive: true);
            if (!confirmed)
            {
                return;
            }

            IsResetting = true;
            try
            {
                await _demoDataService.ResetAsync();
                _toastService.Show("데모 데이터로 초기화했습니다.", ToastKind.Success);
                _regionManager.RequestNavigate("MainRegion", "TableManagementView");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "데모 데이터 초기화 실패");
                await _dialogService.AlertAsync("초기화하지 못했습니다", ex.GetBaseException().Message, DialogTone.Danger);
            }
            finally
            {
                IsResetting = false;
            }
        }

        /// <summary>%LocalAppData% 아래 경로는 사용자 폴더 이름이 화면에 드러나지 않게 줄여 보여 준다.</summary>
        private static string ShortenLocalAppData(string location)
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return !string.IsNullOrEmpty(localAppData) && location.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase)
                ? "%LocalAppData%" + location[localAppData.Length..]
                : location;
        }

        private void RaisePrintModeChanged()
        {
            RaisePropertyChanged(nameof(IsPrintPreview));
            RaisePropertyChanged(nameof(IsPrintPrinter));
            RaisePropertyChanged(nameof(IsPrintOff));
        }

        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            RaisePropertyChanged(nameof(IsLightTheme));
            RaisePropertyChanged(nameof(IsDarkTheme));
            RaisePrintModeChanged();
            RaisePropertyChanged(nameof(SelectedCutoff));
            RaisePropertyChanged(nameof(SelectedElapsedAlert));
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
    }

    public sealed record CutoffOption(int Hour, string Label);

    public sealed record ElapsedAlertOption(int WarningMinutes, string Label);
}
