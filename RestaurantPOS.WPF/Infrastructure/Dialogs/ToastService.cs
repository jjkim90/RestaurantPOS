using System.Collections.ObjectModel;
using System.Windows.Input;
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

        /// <summary>
        /// 동작 버튼이 하나 달린 알림. 화면을 가리지 않으면서 "필요하면 눌러서 보기"를 건넬 때 쓴다
        /// (예: 주방 주문서 미리보기). 버튼을 누르면 알림은 바로 사라진다.
        /// </summary>
        void Show(string message, ToastKind kind, string actionText, Action action, TimeSpan? duration = null);
    }

    public sealed class ToastItem
    {
        public ToastItem(string message, ToastKind kind, string? actionText = null, ICommand? actionCommand = null)
        {
            Message = message;
            Kind = kind;
            ActionText = actionText;
            ActionCommand = actionCommand;
        }

        public string Message { get; }

        public ToastKind Kind { get; }

        public string? ActionText { get; }

        public ICommand? ActionCommand { get; internal set; }

        /// <summary>동작 버튼이 있는 알림만 눌림을 받는다. 없는 알림은 아래 화면의 터치를 막지 않는다.</summary>
        public bool HasAction => ActionCommand != null;
    }

    public sealed class ToastService : IToastService
    {
        private const int MaxVisible = 3;
        private static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(2.8);

        // 동작 버튼은 읽고 누를 시간이 필요하다.
        private static readonly TimeSpan ActionDuration = TimeSpan.FromSeconds(6);

        public ObservableCollection<ToastItem> Toasts { get; } = new();

        public void Show(string message, ToastKind kind = ToastKind.Success, TimeSpan? duration = null)
        {
            Add(new ToastItem(message, kind), duration ?? DefaultDuration);
        }

        public void Show(string message, ToastKind kind, string actionText, Action action, TimeSpan? duration = null)
        {
            var item = new ToastItem(message, kind, actionText);
            item.ActionCommand = new DelegateCommand(() =>
            {
                Toasts.Remove(item);
                action();
            });
            Add(item, duration ?? ActionDuration);
        }

        private void Add(ToastItem item, TimeSpan duration)
        {
            Toasts.Add(item);
            while (Toasts.Count > MaxVisible)
            {
                Toasts.RemoveAt(0);
            }

            var timer = new DispatcherTimer { Interval = duration };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                Toasts.Remove(item);
            };
            timer.Start();
        }
    }
}
