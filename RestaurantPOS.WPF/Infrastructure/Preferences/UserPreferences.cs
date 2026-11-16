using System.IO;
using System.Text.Json;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Time;
using RestaurantPOS.WPF.Infrastructure.Theming;
using Serilog;

namespace RestaurantPOS.WPF.Infrastructure.Preferences
{
    /// <summary>Per-machine UI preferences (theme) kept outside the database.</summary>
    public interface IUserPreferences
    {
        AppTheme Theme { get; set; }

        /// <summary>시스템 설정에서 고른 출력 방식. 고른 적이 없으면 null(설정 파일 값을 따름).</summary>
        PrintMode? PrintMode { get; set; }

        /// <summary>영업일 마감 시각(0~6시). 고른 적이 없으면 05시.</summary>
        int BusinessDayCutoffHour { get; set; }

        /// <summary>
        /// 테이블 카드의 경과 시간이 주황으로 바뀌는 분. 그 두 배가 되면 빨강이다. 0이면 색 알림을 끈다.
        /// 고른 적이 없으면 30분(주황 30분·빨강 60분).
        /// </summary>
        int ElapsedWarningMinutes { get; set; }

        /// <summary>영수증에 찍을 매장 이름. 정한 적이 없으면 null(예시 이름을 쓴다).</summary>
        string? StoreName { get; set; }

        /// <summary>영수증에 찍을 매장 전화번호. 정한 적이 없으면 null, 빈 문자열이면 찍지 않는다.</summary>
        string? StorePhone { get; set; }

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

        /// <summary>설정 파일의 Preferences:Path가 있으면 그 파일을, 비어 있으면 기본 위치를 쓴다.</summary>
        public static UserPreferences Create(string? configuredPath) =>
            string.IsNullOrWhiteSpace(configuredPath)
                ? new UserPreferences()
                : new UserPreferences(Environment.ExpandEnvironmentVariables(configuredPath.Trim()));

        public AppTheme Theme
        {
            get => _data.Theme;
            set => _data.Theme = value;
        }

        public PrintMode? PrintMode
        {
            get => _data.PrintMode;
            set => _data.PrintMode = value;
        }

        public int BusinessDayCutoffHour
        {
            get => BusinessDay.NormalizeCutoffHour(_data.BusinessDayCutoffHour);
            set => _data.BusinessDayCutoffHour = BusinessDay.NormalizeCutoffHour(value);
        }

        public int ElapsedWarningMinutes
        {
            get => _data.ElapsedWarningMinutes is >= 0 and <= 240 ? _data.ElapsedWarningMinutes.Value : 30;
            set => _data.ElapsedWarningMinutes = Math.Clamp(value, 0, 240);
        }

        public string? StoreName
        {
            get => _data.StoreName;
            set => _data.StoreName = value;
        }

        public string? StorePhone
        {
            get => _data.StorePhone;
            set => _data.StorePhone = value;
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

            public PrintMode? PrintMode { get; set; }

            public int? BusinessDayCutoffHour { get; set; }

            public int? ElapsedWarningMinutes { get; set; }

            public string? StoreName { get; set; }

            public string? StorePhone { get; set; }
        }
    }
}
