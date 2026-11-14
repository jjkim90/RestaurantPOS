namespace RestaurantPOS.WPF.Infrastructure.Dialogs
{
    /// <summary>Confirm/alert dialog content rendered by MessageDialogView.</summary>
    public sealed class MessageDialogViewModel : BindableBase, IDialogContent
    {
        public MessageDialogViewModel(string title, string message, DialogTone tone, string confirmText, string? cancelText, bool destructive)
        {
            Title = title;
            Message = message;
            Tone = tone;
            ConfirmText = confirmText;
            CancelText = cancelText ?? string.Empty;
            IsDestructive = destructive;

            ConfirmCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(true)));
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(false)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title { get; }

        public string Message { get; }

        public DialogTone Tone { get; }

        public string ConfirmText { get; }

        public string CancelText { get; }

        public bool ShowCancel => !string.IsNullOrEmpty(CancelText);

        public bool IsDestructive { get; }

        /// <summary>Enter confirms only when the action is safe to repeat by accident.</summary>
        public bool IsConfirmDefault => !IsDestructive;

        public DelegateCommand ConfirmCommand { get; }

        public DelegateCommand CancelCommand { get; }
    }
}
