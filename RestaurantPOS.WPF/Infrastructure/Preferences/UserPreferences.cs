using System.IO;
using System.Text.Json;
using RestaurantPOS.WPF.Infrastructure.Theming;
using Serilog;

namespace RestaurantPOS.WPF.Infrastructure.Preferences
{
    /// <summary>Per-machine UI preferences (theme) kept outside the database.</summary>
    public interface IUserPreferences
    {
        AppTheme Theme { get; set; }

        void Save();
    }

    /// <summary>Stores preferences as JSON under %LocalAppData%\RestaurantPOS\preferences.json.</summary>
    public sealed class UserPreferences : IUserPreferences
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
        private readonly string _path;
        private Data _data = new();

        public UserPreferences()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestaurantPOS", "preferences.json"))
        {
        }

        public UserPreferences(string path)
        {
            _path = path;
            Load();
        }

        public AppTheme Theme
        {
            get => _data.Theme;
            set => _data.Theme = value;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, JsonSerializer.Serialize(_data, JsonOptions));
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "환경설정을 저장하지 못했습니다: {Path}", _path);
            }
        }

        private void Load()
        {
            try
            {
                if (File.Exists(_path))
                {
                    _data = JsonSerializer.Deserialize<Data>(File.ReadAllText(_path)) ?? new Data();
                }
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "환경설정을 읽지 못해 기본값을 씁니다: {Path}", _path);
                _data = new Data();
            }
        }

        private sealed class Data
        {
            public AppTheme Theme { get; set; } = AppTheme.Light;
        }
    }
}
