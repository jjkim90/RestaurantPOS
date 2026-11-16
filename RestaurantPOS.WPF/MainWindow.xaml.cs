using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using RestaurantPOS.WPF.Infrastructure.Controls;
using RestaurantPOS.WPF.ViewModels;
using Wpf.Ui.Controls;

namespace RestaurantPOS.WPF
{
    /// <summary>
    /// Application shell: title bar, app bar and the main navigation region.
    /// </summary>
    public partial class MainWindow : FluentWindow
    {
        private const int IconBig = 1;
        private const int IconSmall = 0;
        private const int WmSetIcon = 0x0080;

        private readonly ShellViewModel _viewModel;
        private Rect _restoreBounds;
        private WindowState _restoreState;

        public MainWindow(ShellViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            SourceInitialized += (_, _) => ApplyWindowIcons();
            PreviewKeyDown += OnPreviewKeyDown;
            SizeChanged += (_, e) => Compact.SetIsCompact(this, Compact.ShouldBeCompact(e.NewSize.Width, e.NewSize.Height));
        }

        // Esc closes the top in-app dialog before any screen sees the key.
        private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape && _viewModel.DialogService.CancelTop())
            {
                e.Handled = true;
            }
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ShellViewModel.IsFullScreen))
            {
                ApplyFullScreen(_viewModel.IsFullScreen);
            }
        }

        /// <summary>
        /// Covers the whole monitor (including the taskbar) for kiosk-style use, and restores the
        /// previous bounds when turned off.
        /// </summary>
        private void ApplyFullScreen(bool fullScreen)
        {
            if (fullScreen)
            {
                _restoreState = WindowState;
                _restoreBounds = WindowState == WindowState.Normal
                    ? new Rect(Left, Top, Width, Height)
                    : RestoreBounds;

                var monitor = GetMonitorBounds();
                WindowState = WindowState.Normal;
                ResizeMode = ResizeMode.NoResize;
                Left = monitor.Left;
                Top = monitor.Top;
                Width = monitor.Width;
                Height = monitor.Height;
            }
            else
            {
                ResizeMode = ResizeMode.CanResize;
                if (!_restoreBounds.IsEmpty)
                {
                    Left = _restoreBounds.Left;
                    Top = _restoreBounds.Top;
                    Width = _restoreBounds.Width;
                    Height = _restoreBounds.Height;
                }
                WindowState = _restoreState;
            }
        }

        private Rect GetMonitorBounds()
        {
            var handle = new WindowInteropHelper(this).Handle;
            var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            {
                return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            }

            var dpi = VisualTreeHelper.GetDpi(this);
            return new Rect(
                info.Monitor.Left / dpi.DpiScaleX,
                info.Monitor.Top / dpi.DpiScaleY,
                (info.Monitor.Right - info.Monitor.Left) / dpi.DpiScaleX,
                (info.Monitor.Bottom - info.Monitor.Top) / dpi.DpiScaleY);
        }

        /// <summary>
        /// Sets crisp taskbar and title icons from app.ico at the system icon sizes.
        /// </summary>
        private void ApplyWindowIcons()
        {
            var iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "app.ico");
            if (!File.Exists(iconPath))
            {
                return;
            }

            var windowHandle = new WindowInteropHelper(this).Handle;
            var big = LoadImage(IntPtr.Zero, iconPath, IconImageType, GetSystemMetrics(SmCxIcon), GetSystemMetrics(SmCyIcon), LrLoadFromFile);
            var small = LoadImage(IntPtr.Zero, iconPath, IconImageType, GetSystemMetrics(SmCxSmIcon), GetSystemMetrics(SmCySmIcon), LrLoadFromFile);
            if (big != IntPtr.Zero)
            {
                SendMessage(windowHandle, WmSetIcon, (IntPtr)IconBig, big);
            }
            if (small != IntPtr.Zero)
            {
                SendMessage(windowHandle, WmSetIcon, (IntPtr)IconSmall, small);
            }
        }

        private const uint IconImageType = 1;
        private const uint LrLoadFromFile = 0x10;
        private const int SmCxIcon = 11;
        private const int SmCyIcon = 12;
        private const int SmCxSmIcon = 49;
        private const int SmCySmIcon = 50;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadImage(IntPtr instance, string name, uint type, int cx, int cy, uint load);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        private const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
