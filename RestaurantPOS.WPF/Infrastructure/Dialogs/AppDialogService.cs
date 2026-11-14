using System.Collections.ObjectModel;
using System.Windows;

namespace RestaurantPOS.WPF.Infrastructure.Dialogs
{
    public sealed class AppDialogService : IAppDialogService
    {
        public ObservableCollection<DialogRequest> Dialogs { get; } = new();

        public async Task<bool> ConfirmAsync(string title, string message, string confirmText = "확인", string cancelText = "취소", bool destructive = false)
        {
            var dialog = new MessageDialogViewModel(title, message, destructive ? DialogTone.Danger : DialogTone.Info, confirmText, cancelText, destructive);
            return await ShowAsync(dialog) is true;
        }

        public Task AlertAsync(string title, string message, DialogTone tone = DialogTone.Info, string closeText = "확인")
        {
            var dialog = new MessageDialogViewModel(title, message, tone, closeText, cancelText: null, destructive: false);
            return ShowAsync(dialog);
        }

        public Task<object?> ShowAsync(object content, bool closeOnEscape = true)
        {
            var request = new DialogRequest(content, closeOnEscape);
            var dialogContent = content as IDialogContent ?? (content as FrameworkElement)?.DataContext as IDialogContent;
            if (dialogContent != null)
            {
                EventHandler<DialogCloseRequestedEventArgs>? handler = null;
                handler = (_, e) =>
                {
                    dialogContent.CloseRequested -= handler;
                    Close(request, e.Result);
                };
                dialogContent.CloseRequested += handler;
            }

            Dialogs.Add(request);
            return request.Completion.Task;
        }

        public bool CancelTop()
        {
            var top = Dialogs.LastOrDefault();
            if (top is null || !top.CloseOnEscape)
            {
                return false;
            }

            var guard = top.Content as IDialogGuard ?? (top.Content as FrameworkElement)?.DataContext as IDialogGuard;
            if (guard is { CanCancel: false })
            {
                return true;
            }

            Close(top, null);
            return true;
        }

        private void Close(DialogRequest request, object? result)
        {
            if (Dialogs.Remove(request))
            {
                request.Completion.TrySetResult(result);
            }
        }
    }
}
