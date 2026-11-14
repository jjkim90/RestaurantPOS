using System.Reflection;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Theming;

namespace RestaurantPOS.WPF.Modules.SettingsModule.ViewModels
{
    /// <summary>System settings: screen theme and app information.</summary>
    public class SystemSettingsViewModel : BindableBase, INavigationAware
    {
        private readonly IThemeService _themeService;
        private readonly IUserPreferences _preferences;
        private readonly IToastService _toastService;

        public SystemSettingsViewModel(IThemeService themeService, IUserPreferences preferences, IToastService toastService)
        {
            _themeService = themeService;
            _preferences = preferences;
            _toastService = toastService;
            SelectThemeCommand = new DelegateCommand<string>(OnSelectTheme);
        }

        public DelegateCommand<string> SelectThemeCommand { get; }

        public bool IsLightTheme => _themeService.Current == AppTheme.Light;
        public bool IsDarkTheme => _themeService.Current == AppTheme.Dark;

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

        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            RaisePropertyChanged(nameof(IsLightTheme));
            RaisePropertyChanged(nameof(IsDarkTheme));
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
    }
}
