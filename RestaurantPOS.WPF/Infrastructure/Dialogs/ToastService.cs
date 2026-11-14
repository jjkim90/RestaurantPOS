using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace RestaurantPOS.WPF.Infrastructure.Dialogs
{
    public enum ToastKind
    {
        Success,
        Info,
        Warning,
        Error
    }

    /// <summary>Short, non-blocking notices for results that need no decision (e.g. "sent to kitchen").</summary>
    public interface IToastService
    {
        ObservableCollection<ToastItem> Toasts { get; }

        void Show(string message, ToastKind kind = ToastKind.Success, TimeSpan? duration = null);
    }

    public sealed class ToastItem
    {
        public ToastItem(string message, ToastKind kind)
        {
            Message = message;
            Kind = kind;
        }

        public string Message { get; }

        public ToastKind Kind { get; }
    }

    public sealed class ToastService : IToastService
    {
        private const int MaxVisible = 3;
        private static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(2.8);

        public ObservableCollection<ToastItem> Toasts { get; } = new();

        public void Show(string message, ToastKind kind = ToastKind.Success, TimeSpan? duration = null)
        {
            var item = new ToastItem(message, kind);
            Toasts.Add(item);
            while (Toasts.Count > MaxVisible)
            {
                Toasts.RemoveAt(0);
            }

            var timer = new DispatcherTimer { Interval = duration ?? DefaultDuration };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                Toasts.Remove(item);
            };
            timer.Start();
        }
    }
}
