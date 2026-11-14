using System.Collections.ObjectModel;

namespace RestaurantPOS.WPF.Infrastructure.Dialogs
{
    public enum DialogTone
    {
        Info,
        Success,
        Warning,
        Danger
    }

    /// <summary>
    /// In-window dialogs shown as an overlay on the shell. Replaces Win32 message boxes so dialogs
    /// match the app theme, keep touch-sized buttons and can be replaced by fakes in tests.
    /// </summary>
    public interface IAppDialogService
    {
        /// <summary>Dialogs currently open, bottom to top. Bound by the shell's dialog layer.</summary>
        ObservableCollection<DialogRequest> Dialogs { get; }

        /// <summary>
        /// Asks for confirmation. The confirm button sits on the right; destructive confirmations use the
        /// danger style and are never the default button.
        /// </summary>
        Task<bool> ConfirmAsync(string title, string message, string confirmText = "확인", string cancelText = "취소", bool destructive = false);

        Task AlertAsync(string title, string message, DialogTone tone = DialogTone.Info, string closeText = "확인");

        /// <summary>
        /// Shows custom content (a view model with an implicit template, or a view). Completes with the
        /// result passed by <see cref="IDialogContent.CloseRequested"/>, or null when cancelled.
        /// </summary>
        Task<object?> ShowAsync(object content, bool closeOnEscape = true);

        /// <summary>Cancels the top dialog if it allows it (Esc key).</summary>
        bool CancelTop();
    }

    /// <summary>Implemented by dialog view models that close themselves.</summary>
    public interface IDialogContent
    {
        event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;
    }

    /// <summary>Lets a dialog refuse Esc while it is busy (e.g. a card payment in progress).</summary>
    public interface IDialogGuard
    {
        bool CanCancel { get; }
    }

    public sealed class DialogCloseRequestedEventArgs : EventArgs
    {
        public DialogCloseRequestedEventArgs(object? result)
        {
            Result = result;
        }

        public object? Result { get; }
    }

    public sealed class DialogRequest
    {
        public DialogRequest(object content, bool closeOnEscape)
        {
            Content = content;
            CloseOnEscape = closeOnEscape;
        }

        public object Content { get; }

        public bool CloseOnEscape { get; }

        internal TaskCompletionSource<object?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
