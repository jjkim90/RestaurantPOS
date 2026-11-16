using System.IO;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Theming;

namespace RestaurantPOS.Tests.Preferences
{
    public class UserPreferencesTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "RestaurantPOS.Tests", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        [Fact]
        public void 설정한_경로의_파일에_저장하고_다시_읽는다()
        {
            var path = Path.Combine(_directory, "preferences.json");

            var preferences = UserPreferences.Create(path);
            preferences.Theme = AppTheme.Dark;
            preferences.PrintMode = PrintMode.Off;
            preferences.Save();

            Assert.True(File.Exists(path));
            var reloaded = UserPreferences.Create(path);
            Assert.Equal(AppTheme.Dark, reloaded.Theme);
            Assert.Equal(PrintMode.Off, reloaded.PrintMode);
        }

        [Fact]
        public void 고른_적_없는_값은_기본값이고_바꾼_값은_다시_읽어도_유지된다()
        {
            var path = Path.Combine(_directory, "preferences.json");
            var preferences = UserPreferences.Create(path);
            Assert.Equal(5, preferences.BusinessDayCutoffHour);
            Assert.Equal(30, preferences.ElapsedWarningMinutes);

            Assert.Null(preferences.StoreName);
            Assert.Null(preferences.StorePhone);

            preferences.BusinessDayCutoffHour = 0;
            preferences.ElapsedWarningMinutes = 0;   // 0은 "끄기"라는 뜻이라 기본값으로 되돌아가면 안 된다
            preferences.StoreName = "한옥마루";
            preferences.StorePhone = string.Empty;    // 빈 문자열은 "전화번호를 찍지 않음"이라 null로 돌아가면 안 된다
            preferences.Save();

            var reloaded = UserPreferences.Create(path);
            Assert.Equal(0, reloaded.BusinessDayCutoffHour);
            Assert.Equal(0, reloaded.ElapsedWarningMinutes);
            Assert.Equal("한옥마루", reloaded.StoreName);
            Assert.Equal(string.Empty, reloaded.StorePhone);
        }
    }
}
