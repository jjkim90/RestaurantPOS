using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace RestaurantPOS.WPF.Infrastructure.Theming
{
    public enum AppTheme
    {
        Light,
        Dark
    }

    public interface IThemeService
    {
        AppTheme Current { get; }

        event EventHandler? ThemeChanged;

        void Apply(AppTheme theme);
    }

    /// <summary>
    /// Swaps the semantic color dictionary (Themes/Colors.*.xaml) and keeps WPF-UI in the same mode.
    /// </summary>
    public sealed class ThemeService : IThemeService
    {
        private static readonly System.Windows.Media.Color BrandAccent = System.Windows.Media.Color.FromRgb(0x2F, 0x6F, 0xED);

        public AppTheme Current { get; private set; } = AppTheme.Light;

        public event EventHandler? ThemeChanged;

        public void Apply(AppTheme theme)
        {
            var dictionaries = System.Windows.Application.Current.Resources.MergedDictionaries;
            var palette = new System.Windows.ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/RestaurantPOS.WPF;component/Themes/Colors.{theme}.xaml", UriKind.Absolute)
            };

            var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Themes/Colors.") == true);
            if (current is null)
            {
                dictionaries.Add(palette);
            }
            else
            {
                dictionaries[dictionaries.IndexOf(current)] = palette;
            }

            var uiTheme = theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(uiTheme, WindowBackdropType.None, false);
            ApplicationAccentColorManager.Apply(BrandAccent, uiTheme);

            Current = theme;
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
