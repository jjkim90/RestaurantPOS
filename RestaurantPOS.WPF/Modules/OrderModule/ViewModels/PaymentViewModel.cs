using RestaurantPOS.Core.DTOs;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Payments;
using System.Globalization;

namespace RestaurantPOS.WPF.Modules.OrderModule.ViewModels
{
    public enum PaymentMethodKind
    {
        Cash,
        Card
    }

    /// <summary>Result of the payment overlay. Method uses the stored values "Cash" / "Card".</summary>
    public sealed record PaymentOutcome(string Method, string? PaymentKey, string? TransactionId, decimal Amount, decimal Received, decimal Change);

    /// <summary>
    /// In-app payment overlay: cash with keypad and change calculation, or card through
    /// <see cref="ICardPaymentUi"/>. Closes with a <see cref="PaymentOutcome"/>, or null when cancelled.
    /// </summary>
    public class PaymentViewModel : BindableBase, IDialogContent, IDialogGuard
    {
        private const int MaxDigits = 9;

        private readonly ICardPaymentUi _cardPayment;
        private OrderDTO? _order;
        private PaymentMethodKind _method = PaymentMethodKind.Cash;
        private string _receivedDigits = "0";
        private bool _replaceOnNextKey = true;
        private bool _isProcessing;
        private string _statusMessage = string.Empty;
        private string _errorMessage = string.Empty;
        private string _dialogTitle = "결제";

        public PaymentViewModel(ICardPaymentUi cardPayment)
        {
            _cardPayment = cardPayment;

            SelectCashCommand = new DelegateCommand(() => Method = PaymentMethodKind.Cash, () => !IsProcessing);
            SelectCardCommand = new DelegateCommand(() => Method = PaymentMethodKind.Card, () => !IsProcessing);
            KeyCommand = new DelegateCommand<string>(OnKey);
            BackspaceCommand = new DelegateCommand(OnBackspace);
            ClearCommand = new DelegateCommand(() => SetReceived(0, replaceNext: true));
            ExactCommand = new DelegateCommand(() => SetReceived(TotalAmount, replaceNext: true));
            AddAmountCommand = new DelegateCommand<string>(OnAddAmount);
            CompleteCashCommand = new DelegateCommand(OnCompleteCash, () => !IsShort && TotalAmount > 0 && !IsProcessing);
            StartCardCommand = new DelegateCommand(async () => await StartCardAsync(), () => CardAvailable && !IsProcessing);
            CancelCommand = new DelegateCommand(() => Close(null), () => !IsProcessing);
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public bool CanCancel => !IsProcessing;

        public OrderDTO? Order
        {
            get => _order;
            set
            {
                SetProperty(ref _order, value);
                RaisePropertyChanged(nameof(OrderNumber));
                RaisePropertyChanged(nameof(TableName));
                RaisePropertyChanged(nameof(TotalAmount));
                // 현금은 받은 금액을 결제 금액으로 채워 두고, 키패드를 누르면 새로 입력한다.
                SetReceived(TotalAmount, replaceNext: true);
            }
        }

        /// <summary>Overlay title ("결제", or "재결제" from payment history).</summary>
        public string DialogTitle
        {
            get => _dialogTitle;
            set => SetProperty(ref _dialogTitle, value);
        }

        public string OrderNumber => _order?.OrderNumber ?? string.Empty;
        public string TableName => _order?.TableName ?? string.Empty;
        public decimal TotalAmount => _order?.TotalAmount ?? 0;

        public PaymentMethodKind Method
        {
            get => _method;
            set
            {
                if (SetProperty(ref _method, value))
                {
                    RaisePropertyChanged(nameof(IsCash));
                    RaisePropertyChanged(nameof(IsCard));
                    ErrorMessage = string.Empty;
                    StatusMessage = string.Empty;
                }
            }
        }

        public bool IsCash => Method == PaymentMethodKind.Cash;
        public bool IsCard => Method == PaymentMethodKind.Card;

        public decimal ReceivedAmount => decimal.Parse(_receivedDigits, CultureInfo.InvariantCulture);
        public decimal ChangeAmount => Math.Max(0, ReceivedAmount - TotalAmount);
        public decimal ShortageAmount => Math.Max(0, TotalAmount - ReceivedAmount);
        public bool IsShort => ShortageAmount > 0;

        public bool CardAvailable => _cardPayment.IsAvailable;
        public string CardUnavailableReason => _cardPayment.UnavailableReason;
        public string CardProviderName => _cardPayment.ProviderName;
        public string CardDescription => _cardPayment.Description;
        public bool CardIsDemo => _cardPayment.IsDemo;
        public string? CardTestNotice => _cardPayment.TestNotice;
        public bool HasCardTestNotice => !string.IsNullOrEmpty(_cardPayment.TestNotice);

        public bool IsProcessing
        {
            get => _isProcessing;
            private set
            {
                if (SetProperty(ref _isProcessing, value))
                {
                    RaisePropertyChanged(nameof(CanCancel));
                    RaiseCommandStates();
                }
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set => SetProperty(ref _statusMessage, value);
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                SetProperty(ref _errorMessage, value);
                RaisePropertyChanged(nameof(HasError));
            }
        }

        public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

        public DelegateCommand SelectCashCommand { get; }
        public DelegateCommand SelectCardCommand { get; }
        public DelegateCommand<string> KeyCommand { get; }
        public DelegateCommand BackspaceCommand { get; }
        public DelegateCommand ClearCommand { get; }
        public DelegateCommand ExactCommand { get; }
        public DelegateCommand<string> AddAmountCommand { get; }
        public DelegateCommand CompleteCashCommand { get; }
        public DelegateCommand StartCardCommand { get; }
        public DelegateCommand CancelCommand { get; }

        private void OnKey(string? key)
        {
            if (string.IsNullOrEmpty(key) || !key.All(char.IsDigit))
            {
                return;
            }

            var current = _replaceOnNextKey ? "0" : _receivedDigits;
            var next = (current == "0" ? string.Empty : current) + key;
            next = next.TrimStart('0');
            if (next.Length == 0)
            {
                next = "0";
            }

            if (next.Length <= MaxDigits)
            {
                _receivedDigits = next;
                _replaceOnNextKey = false;
                RaiseCashChanged();
            }
        }

        private void OnBackspace()
        {
            if (_replaceOnNextKey)
            {
                SetReceived(0, replaceNext: false);
                return;
            }

            _receivedDigits = _receivedDigits.Length > 1 ? _receivedDigits[..^1] : "0";
            RaiseCashChanged();
        }

        // Denomination buttons add to what was entered so far (e.g. 50,000 + 10,000).
        private void OnAddAmount(string? amountText)
        {
            if (!decimal.TryParse(amountText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount))
            {
                return;
            }

            var baseAmount = _replaceOnNextKey ? 0 : ReceivedAmount;
            SetReceived(baseAmount + amount, replaceNext: false);
        }

        private void SetReceived(decimal amount, bool replaceNext)
        {
            var digits = ((long)Math.Max(0, amount)).ToString(CultureInfo.InvariantCulture);
            _receivedDigits = digits.Length > MaxDigits ? digits[..MaxDigits] : digits;
            _replaceOnNextKey = replaceNext;
            RaiseCashChanged();
        }

        private void OnCompleteCash()
        {
            if (IsShort)
            {
                return;
            }

            Close(new PaymentOutcome("Cash", null, null, TotalAmount, ReceivedAmount, ChangeAmount));
        }

        private async Task StartCardAsync()
        {
            if (_order is null)
            {
                return;
            }

            IsProcessing = true;
            ErrorMessage = string.Empty;
            StatusMessage = _cardPayment.ProcessingMessage;
            try
            {
                var result = await _cardPayment.RequestAsync(_order, TotalAmount);
                if (result.IsSuccess)
                {
                    StatusMessage = string.Empty;
                    IsProcessing = false;
                    Close(new PaymentOutcome("Card", result.PaymentKey, result.TransactionId, TotalAmount, TotalAmount, 0));
                    return;
                }

                StatusMessage = string.Empty;
                ErrorMessage = result.IsCancelled ? "카드 결제를 취소했습니다. 다시 시도하거나 현금으로 결제하세요." : result.ErrorMessage ?? "카드 결제에 실패했습니다.";
            }
            finally
            {
                IsProcessing = false;
            }
        }

        private void Close(PaymentOutcome? outcome)
        {
            CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(outcome));
        }

        private void RaiseCashChanged()
        {
            RaisePropertyChanged(nameof(ReceivedAmount));
            RaisePropertyChanged(nameof(ChangeAmount));
            RaisePropertyChanged(nameof(ShortageAmount));
            RaisePropertyChanged(nameof(IsShort));
            CompleteCashCommand.RaiseCanExecuteChanged();
        }

        private void RaiseCommandStates()
        {
            SelectCashCommand.RaiseCanExecuteChanged();
            SelectCardCommand.RaiseCanExecuteChanged();
            CompleteCashCommand.RaiseCanExecuteChanged();
            StartCardCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
        }
    }
}
