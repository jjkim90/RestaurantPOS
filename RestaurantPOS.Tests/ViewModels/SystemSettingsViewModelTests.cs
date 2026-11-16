using Prism.Regions;
using RestaurantPOS.Data.Context;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Data;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Theming;
using RestaurantPOS.WPF.Modules.SettingsModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>시스템 설정에서 고른 값이 환경설정에 저장되는지.</summary>
    public sealed class SystemSettingsViewModelTests
    {
        private readonly FakeUserPreferences _preferences = new();
        private readonly FakeToastService _toasts = new();

        private SystemSettingsViewModel CreateViewModel() => new(
            new StubThemeService(),
            _preferences,
            _toasts,
            new RecordingPrintService(),
            new FakeDialogService(),
            new StubDemoDataService(),
            new RegionManager(),
            new DatabaseTarget(RestaurantDatabase.SqliteProvider, "Data Source=test.db"),
            new FakeCardPaymentUi());

        [Fact]
        public void 영업일_마감_시각은_00시부터_06시까지_고르고_기본은_05시다()
        {
            var viewModel = CreateViewModel();

            Assert.Equal(new[] { "00:00", "01:00", "02:00", "03:00", "04:00", "05:00", "06:00" }, viewModel.CutoffOptions.Select(o => o.Label));
            Assert.Equal(5, viewModel.SelectedCutoff?.Hour);
        }

        [Fact]
        public void 영업일_마감_시각을_바꾸면_저장하고_알린다()
        {
            var viewModel = CreateViewModel();

            viewModel.SelectedCutoff = viewModel.CutoffOptions.Single(o => o.Hour == 0);

            Assert.Equal(0, _preferences.BusinessDayCutoffHour);
            Assert.Equal(1, _preferences.SaveCount);
            Assert.Equal(ToastKind.Info, Assert.Single(_toasts.Shown).Kind);

            // 같은 값을 다시 고르면 저장하지 않는다.
            viewModel.SelectedCutoff = viewModel.CutoffOptions.Single(o => o.Hour == 0);
            Assert.Equal(1, _preferences.SaveCount);
        }

        [Fact]
        public void 경과_시간_알림_기준을_바꾸면_저장하고_끄기도_고를_수_있다()
        {
            var viewModel = CreateViewModel();
            Assert.Equal(new[] { "끄기", "20분 · 40분", "30분 · 60분", "45분 · 90분", "60분 · 120분" }, viewModel.ElapsedAlertOptions.Select(o => o.Label));
            Assert.Equal(30, viewModel.SelectedElapsedAlert?.WarningMinutes);

            viewModel.SelectedElapsedAlert = viewModel.ElapsedAlertOptions.Single(o => o.WarningMinutes == 45);
            Assert.Equal(45, _preferences.ElapsedWarningMinutes);
            Assert.Equal(1, _preferences.SaveCount);

            viewModel.SelectedElapsedAlert = viewModel.ElapsedAlertOptions.Single(o => o.WarningMinutes == 0);
            Assert.Equal(0, _preferences.ElapsedWarningMinutes);
            Assert.Equal("경과 시간 색 알림을 껐습니다.", _toasts.Shown[^1].Message);
        }

        private sealed class StubThemeService : IThemeService
        {
            public AppTheme Current { get; private set; }

            public event EventHandler? ThemeChanged;

            public void Apply(AppTheme theme)
            {
                Current = theme;
                ThemeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private sealed class StubDemoDataService : IDemoDataService
        {
            public Task ResetAsync() => Task.CompletedTask;
        }
    }
}
