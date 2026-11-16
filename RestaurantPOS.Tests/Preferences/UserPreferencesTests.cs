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
    }
}
