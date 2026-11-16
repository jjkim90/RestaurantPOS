using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Modules.OrderModule.ViewModels
{
    /// <summary>취소 창에서 고른 수량과 사유.</summary>
    public sealed record OrderCancelChoice(int Quantity, string Reason);

    /// <summary>취소 사유 칩 하나.</summary>
    public sealed class CancelReasonOption : BindableBase
    {
        private bool _isSelected;

        public CancelReasonOption(string text)
        {
            Text = text;
        }

        public string Text { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }

    /// <summary>
    /// 주방으로 보낸 메뉴(또는 주문 전체)를 취소할 때 수량과 사유를 고르는 창. 사유를 골라야 취소할 수 있다.
    /// <see cref="OrderCancelChoice"/>로 닫히고, 닫기를 누르면 null이다.
    /// </summary>
    public class OrderCancelDialogViewModel : BindableBase, IDialogContent
    {
        /// <summary>취소 사유. 주방과 정산에서 이유를 알 수 있게 반드시 하나를 고른다.</summary>
        public static readonly IReadOnlyList<string> ReasonTexts = new[] { "고객 변심", "주문 실수", "품절", "기타" };

        private readonly decimal _unitPrice;
        private readonly decimal? _fixedAmount;
        private int _quantity = 1;

        private OrderCancelDialogViewModel(string title, string description, string confirmText, int maxQuantity, decimal unitPrice, decimal? fixedAmount)
        {
            Title = title;
            Description = description;
            ConfirmText = confirmText;
            MaxQuantity = Math.Max(1, maxQuantity);
            _unitPrice = unitPrice;
            _fixedAmount = fixedAmount;
            Reasons = ReasonTexts.Select(text => new CancelReasonOption(text)).ToList();

            IncreaseCommand = new DelegateCommand(() => Quantity++, () => Quantity < MaxQuantity);
            DecreaseCommand = new DelegateCommand(() => Quantity--, () => Quantity > 1);
            SelectAllCommand = new DelegateCommand(() => Quantity = MaxQuantity);
            SelectReasonCommand = new DelegateCommand<CancelReasonOption>(OnSelectReason);
            ConfirmCommand = new DelegateCommand(
                () => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(new OrderCancelChoice(Quantity, SelectedReason!))),
                () => SelectedReason != null);
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        /// <summary>메뉴 한 줄을 취소한다. 주문 수량이 2개 이상이면 몇 개를 취소할지 고른다(기본 1개).</summary>
        public static OrderCancelDialogViewModel ForItem(string menuName, int orderedQuantity, decimal unitPrice) => new(
            $"{menuName} 취소",
            "주방에 취소 주문서를 보내고 주문 금액에서 뺍니다.",
            "메뉴 취소",
            orderedQuantity,
            unitPrice,
            fixedAmount: null);

        /// <summary>주문 전체를 취소한다(수량 선택 없음).</summary>
        public static OrderCancelDialogViewModel ForOrder(string tableName, decimal orderAmount, string description) => new(
            $"{tableName} 주문 취소",
            description,
            "주문 취소",
            maxQuantity: 1,
            unitPrice: 0,
            fixedAmount: orderAmount);

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title { get; }
        public string Description { get; }
        public string ConfirmText { get; }
        public int MaxQuantity { get; }
        public IReadOnlyList<CancelReasonOption> Reasons { get; }

        /// <summary>주문 수량이 2개 이상일 때만 수량을 고른다.</summary>
        public bool ShowQuantity => MaxQuantity > 1;

        public int Quantity
        {
            get => _quantity;
            set
            {
                if (SetProperty(ref _quantity, Math.Clamp(value, 1, MaxQuantity)))
                {
                    RaisePropertyChanged(nameof(AmountText));
                    RaisePropertyChanged(nameof(QuantityText));
                    IncreaseCommand.RaiseCanExecuteChanged();
                    DecreaseCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public string QuantityText => $"{MaxQuantity}개 중 {Quantity}개";

        /// <summary>취소되는 금액.</summary>
        public string AmountText => $"{_fixedAmount ?? _unitPrice * Quantity:N0}원";

        public string? SelectedReason => Reasons.FirstOrDefault(r => r.IsSelected)?.Text;

        public DelegateCommand IncreaseCommand { get; }
        public DelegateCommand DecreaseCommand { get; }
        public DelegateCommand SelectAllCommand { get; }
        public DelegateCommand<CancelReasonOption> SelectReasonCommand { get; }
        public DelegateCommand ConfirmCommand { get; }
        public DelegateCommand CancelCommand { get; }

        private void OnSelectReason(CancelReasonOption? option)
        {
            if (option == null)
            {
                return;
            }

            foreach (var reason in Reasons)
            {
                reason.IsSelected = ReferenceEquals(reason, option);
            }

            RaisePropertyChanged(nameof(SelectedReason));
            ConfirmCommand.RaiseCanExecuteChanged();
        }
    }
}
