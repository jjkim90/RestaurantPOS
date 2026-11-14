using System.Reflection;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Theming;

namespace RestaurantPOS.WPF.Modules.SettingsModule.ViewModels
{
    /// <summary>System settings: screen theme, print mode and app information.</summary>
    public class SystemSettingsViewModel : BindableBase, INavigationAware
    {
        private readonly IThemeService _themeService;
        private readonly IUserPreferences _preferences;
        private readonly IToastService _toastService;
        private readonly IPrintService _printService;

        public SystemSettingsViewModel(IThemeService themeService, IUserPreferences preferences, IToastService toastService, IPrintService printService)
        {
            _themeService = themeService;
            _preferences = preferences;
            _toastService = toastService;
            _printService = printService;
            SelectThemeCommand = new DelegateCommand<string>(OnSelectTheme);
            SelectPrintModeCommand = new DelegateCommand<string>(OnSelectPrintMode);
        }

        public DelegateCommand<string> SelectThemeCommand { get; }
        public DelegateCommand<string> SelectPrintModeCommand { get; }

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
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
    }
}
