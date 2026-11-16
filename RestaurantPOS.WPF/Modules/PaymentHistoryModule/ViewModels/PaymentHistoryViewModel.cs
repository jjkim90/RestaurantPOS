using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Time;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;
using Serilog;
using System.Collections.ObjectModel;
using System.Globalization;

namespace RestaurantPOS.WPF.Modules.PaymentHistoryModule.ViewModels
{
    public enum HistoryPeriod
    {
        Today,
        Yesterday,
        ThisWeek,
        Custom
    }

    /// <summary>
    /// Payment history: period/method filters, sync-failure view, receipt reprint, cancel and re-payment.
    /// </summary>
    public class PaymentHistoryViewModel : BindableBase, INavigationAware
    {
        private static readonly CultureInfo Korean = new("ko-KR");

        /// <summary>한 번에 불러오는 행 수. 나머지는 "더 보기"로 이어 붙인다.</summary>
        internal const int PageSize = 50;

        private readonly IPaymentHistoryService _paymentHistoryService;
        private readonly IOrderService _orderService;
        private readonly IPrintService _printService;
        private readonly IPaymentSyncService _paymentSyncService;
        private readonly IAppDialogService _dialogService;
        private readonly IToastService _toastService;
        private readonly IContainerProvider _containerProvider;
        private readonly IBusinessClock _clock;

        private PaymentHistoryRow? _selectedRow;
        private HistoryPeriod _period = HistoryPeriod.Today;
        private DateTime _startDate;
        private DateTime _endDate;
        private string _methodFilter = "전체";
        private bool _showOnlySyncFailed;
        private int _failedSyncCount;
        private bool _isLoading;
        private int _resultCount;
        private string _searchText = string.Empty;
        private string _appliedSearch = string.Empty;
        private decimal _resultPaidTotal;

        public PaymentHistoryViewModel(
            IPaymentHistoryService paymentHistoryService,
            IOrderService orderService,
            IPrintService printService,
            IPaymentSyncService paymentSyncService,
            IAppDialogService dialogService,
            IToastService toastService,
            IContainerProvider containerProvider,
            IBusinessClock clock)
        {
            _clock = clock;
            _startDate = clock.Today;
            _endDate = clock.Today;
            _paymentHistoryService = paymentHistoryService;
            _orderService = orderService;
            _printService = printService;
            _paymentSyncService = paymentSyncService;
            _dialogService = dialogService;
            _toastService = toastService;
            _containerProvider = containerProvider;

            SelectPeriodCommand = new DelegateCommand<string>(async p => await OnSelectPeriodAsync(p));
            SelectMethodCommand = new DelegateCommand<string>(async m => await OnSelectMethodAsync(m));
            ToggleSyncFailedCommand = new DelegateCommand(async () =>
            {
                ShowOnlySyncFailed = !ShowOnlySyncFailed;
                await LoadPaymentHistoryAsync();
            });
            SearchCommand = new DelegateCommand(async () => await LoadPaymentHistoryAsync());
            LoadMoreCommand = new DelegateCommand(async () => await LoadMoreAsync(), () => HasMore && !IsLoading);
            ApplySearchCommand = new DelegateCommand(async () => await ApplySearchAsync());
            ReprintReceiptCommand = new DelegateCommand(async () => await ReprintReceiptAsync());
            CancelPaymentCommand = new DelegateCommand<PaymentTransactionDTO>(async p => await CancelPaymentAsync(p));
            RetryPaymentCommand = new DelegateCommand<PaymentTransactionDTO>(async p => await RetryPaymentAsync(p));
            RetrySyncCommand = new DelegateCommand<PaymentTransactionDTO>(async p => await RetrySyncAsync(p));
        }

        #region Properties
        public ObservableCollection<PaymentHistoryRow> Orders { get; } = new();

        public PaymentHistoryRow? SelectedRow
        {
            get => _selectedRow;
            set
            {
                if (SetProperty(ref _selectedRow, value))
                {
                    RaisePropertyChanged(nameof(SelectedOrder));
                    RaisePropertyChanged(nameof(IsOrderSelected));
                }
            }
        }

        public PaymentHistoryDTO? SelectedOrder => SelectedRow?.Order;
        public bool IsOrderSelected => SelectedRow != null;

        public HistoryPeriod Period
        {
            get => _period;
            private set
            {
                if (SetProperty(ref _period, value))
                {
                    RaisePropertyChanged(nameof(IsCustomPeriod));
                    RaisePropertyChanged(nameof(PeriodText));
                }
            }
        }

        public bool IsCustomPeriod => Period == HistoryPeriod.Custom;

        public DateTime StartDate
        {
            get => _startDate;
            set
            {
                SetProperty(ref _startDate, value);
                RaisePropertyChanged(nameof(PeriodText));
            }
        }

        public DateTime EndDate
        {
            get => _endDate;
            set
            {
                SetProperty(ref _endDate, value);
                RaisePropertyChanged(nameof(PeriodText));
            }
        }

        public string PeriodText => StartDate.Date == EndDate.Date
            ? StartDate.ToString("M월 d일 (ddd)", Korean)
            : $"{StartDate.ToString("M월 d일", Korean)} ~ {EndDate.ToString("M월 d일", Korean)}";

        public string MethodFilter
        {
            get => _methodFilter;
            private set => SetProperty(ref _methodFilter, value);
        }

        public bool ShowOnlySyncFailed
        {
            get => _showOnlySyncFailed;
            set => SetProperty(ref _showOnlySyncFailed, value);
        }

        public int FailedSyncCount
        {
            get => _failedSyncCount;
            private set
            {
                SetProperty(ref _failedSyncCount, value);
                RaisePropertyChanged(nameof(HasFailedSync));
            }
        }

        public bool HasFailedSync => FailedSyncCount > 0;

        /// <summary>
        /// 검색어(주문번호·테이블·금액). 입력만으로는 조회하지 않고 Enter나 검색 버튼으로 적용한다.
        /// 적용해 둔 검색어를 지우면 바로 전체 목록으로 돌아간다.
        /// </summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value ?? string.Empty) && _searchText.Trim().Length == 0 && _appliedSearch.Length > 0)
                {
                    _ = ApplySearchAsync();
                }
            }
        }

        /// <summary>지금 목록에 적용된 검색어가 있는지(머리줄에 "검색 결과"를 붙일 때 쓴다).</summary>
        public bool IsSearching => _appliedSearch.Length > 0;

        public bool IsLoading
        {
            get => _isLoading;
            private set
            {
                if (SetProperty(ref _isLoading, value))
                {
                    LoadMoreCommand.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>조회 조건에 맞는 전체 건수(불러온 행 수가 아니다).</summary>
        public int ResultCount
        {
            get => _resultCount;
            private set
            {
                if (SetProperty(ref _resultCount, value))
                {
                    RaiseLoadedChanged();
                }
            }
        }

        /// <summary>아직 불러오지 않은 행이 있는지.</summary>
        public bool HasMore => Orders.Count < ResultCount;

        public int RemainingCount => Math.Max(0, ResultCount - Orders.Count);

        /// <summary>머리줄의 건수. 일부만 불러왔으면 "120건 중 50건 표시".</summary>
        public string CountText => (IsSearching ? "검색 " : string.Empty) +
            (HasMore ? $"{ResultCount:N0}건 중 {Orders.Count:N0}건 표시" : $"{ResultCount:N0}건");

        /// <summary>조회 조건에 맞는 전체 결제 합계.</summary>
        public decimal ResultPaidTotal
        {
            get => _resultPaidTotal;
            private set => SetProperty(ref _resultPaidTotal, value);
        }

        public bool HasNoResults => !IsLoading && Orders.Count == 0;
        #endregion

        #region Commands
        public DelegateCommand<string> SelectPeriodCommand { get; }
        public DelegateCommand<string> SelectMethodCommand { get; }
        public DelegateCommand ToggleSyncFailedCommand { get; }
        public DelegateCommand SearchCommand { get; }
        public DelegateCommand LoadMoreCommand { get; }
        public DelegateCommand ApplySearchCommand { get; }
        public DelegateCommand ReprintReceiptCommand { get; }
        public DelegateCommand<PaymentTransactionDTO> CancelPaymentCommand { get; }
        public DelegateCommand<PaymentTransactionDTO> RetryPaymentCommand { get; }
        public DelegateCommand<PaymentTransactionDTO> RetrySyncCommand { get; }
        #endregion

        internal async Task OnSelectPeriodAsync(string? periodName)
        {
            if (!Enum.TryParse<HistoryPeriod>(periodName, out var period))
            {
                return;
            }

            Period = period;
            if (!ApplyPeriodDates())
            {
                return; // 직접 선택: 날짜를 고른 뒤 조회 버튼으로 검색
            }

            await LoadPaymentHistoryAsync();
        }

        /// <summary>
        /// 오늘·어제·이번 주를 지금의 영업일 기준 날짜로 맞춘다. 날짜는 모두 영업일이며, 실제 시각 범위는
        /// 조회할 때 마감 시각을 붙여 만든다. 직접 선택이면 날짜를 건드리지 않고 false를 돌려준다.
        /// </summary>
        private bool ApplyPeriodDates()
        {
            var today = _clock.Today;
            switch (Period)
            {
                case HistoryPeriod.Today:
                    StartDate = today;
                    EndDate = today;
                    return true;
                case HistoryPeriod.Yesterday:
                    StartDate = today.AddDays(-1);
                    EndDate = today.AddDays(-1);
                    return true;
                case HistoryPeriod.ThisWeek:
                    var offset = ((int)today.DayOfWeek + 6) % 7; // 월요일 시작
                    StartDate = today.AddDays(-offset);
                    EndDate = today;
                    return true;
                default:
                    return false;
            }
        }

        private async Task OnSelectMethodAsync(string? method)
        {
            MethodFilter = string.IsNullOrEmpty(method) ? "전체" : method;
            await LoadPaymentHistoryAsync();
        }

        private PaymentHistoryFilterDTO BuildFilter(int offset, int take) => new()
        {
            StartDate = _clock.StartOf(StartDate),
            EndDate = _clock.EndOf(EndDate),
            PaymentMethod = MethodFilter switch
            {
                "현금" => "Cash",
                "카드" => "Card",
                _ => null
            },
            ShowOnlySyncFailed = ShowOnlySyncFailed,
            SearchText = _appliedSearch.Length > 0 ? _appliedSearch : null,
            Offset = offset,
            PageSize = take
        };

        /// <summary>
        /// 첫 쪽부터 다시 불러온다. keepLoaded가 true면 이미 펼쳐 본 만큼을 한 번에 다시 불러와
        /// 취소·재결제 뒤에도 보던 위치와 선택이 유지된다.
        /// </summary>
        internal async Task LoadPaymentHistoryAsync(int? keepOrderId = null, bool keepLoaded = false)
        {
            var selectedId = keepOrderId ?? SelectedRow?.Order.OrderId;
            var take = keepLoaded ? Math.Max(PageSize, Orders.Count) : PageSize;
            IsLoading = true;
            try
            {
                var filter = BuildFilter(0, take);
                var (items, _) = await _paymentHistoryService.GetPaymentHistoryAsync(filter);
                var summary = await _paymentHistoryService.GetPaymentHistorySummaryAsync(filter);
                FailedSyncCount = await _paymentSyncService.GetFailedTransactionCountAsync();

                // 서버가 정한 순서(최근 결제순)를 그대로 써야 "더 보기"로 이어 붙인 행이 어긋나지 않는다.
                Orders.Clear();
                foreach (var item in items)
                {
                    Orders.Add(new PaymentHistoryRow(item, StartDate.Date != EndDate.Date));
                }

                // 목록을 다시 불러와도 보던 주문은 계속 선택해 둔다(취소·재결제 후 상세 유지).
                SelectedRow = Orders.FirstOrDefault(o => o.Order.OrderId == selectedId);
                ResultCount = summary.OrderCount;
                ResultPaidTotal = summary.PaidTotal;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제 내역 조회 실패");
                _toastService.Show("결제 내역을 불러오지 못했습니다.", ToastKind.Error);
            }
            finally
            {
                IsLoading = false;
                RaisePropertyChanged(nameof(HasNoResults));
                RaiseLoadedChanged();
            }
        }

        internal async Task ApplySearchAsync()
        {
            _appliedSearch = SearchText.Trim();
            RaisePropertyChanged(nameof(IsSearching));
            await LoadPaymentHistoryAsync();
        }

        /// <summary>다음 쪽을 목록 끝에 이어 붙인다.</summary>
        internal async Task LoadMoreAsync()
        {
            if (!HasMore || IsLoading)
            {
                return;
            }

            IsLoading = true;
            try
            {
                var filter = BuildFilter(Orders.Count, PageSize);
                var (items, totalCount) = await _paymentHistoryService.GetPaymentHistoryAsync(filter);
                var loaded = Orders.Select(o => o.Order.OrderId).ToHashSet();
                foreach (var item in items.Where(i => !loaded.Contains(i.OrderId)))
                {
                    Orders.Add(new PaymentHistoryRow(item, StartDate.Date != EndDate.Date));
                }

                // 그사이 새 결제가 생겼으면 건수만 맞춘다(합계는 다음 조회 때 갱신).
                ResultCount = Math.Max(totalCount, Orders.Count);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제 내역 추가 조회 실패");
                _toastService.Show("결제 내역을 더 불러오지 못했습니다.", ToastKind.Error);
            }
            finally
            {
                IsLoading = false;
                RaiseLoadedChanged();
            }
        }

        private void RaiseLoadedChanged()
        {
            RaisePropertyChanged(nameof(HasMore));
            RaisePropertyChanged(nameof(RemainingCount));
            RaisePropertyChanged(nameof(CountText));
            LoadMoreCommand.RaiseCanExecuteChanged();
        }

        private async Task ReprintReceiptAsync()
        {
            var order = SelectedOrder;
            if (order == null)
            {
                return;
            }

            try
            {
                var printed = await _printService.PrintReceiptForPaymentHistoryAsync(order);
                _toastService.Show(printed ? "영수증을 다시 출력했습니다." : "영수증을 출력하지 못했습니다. 프린터를 확인하세요.",
                    printed ? ToastKind.Success : ToastKind.Warning);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "영수증 재출력 실패 - OrderId: {OrderId}", order.OrderId);
                await _dialogService.AlertAsync("영수증을 출력하지 못했습니다", ex.Message, DialogTone.Danger);
            }
        }

        internal async Task CancelPaymentAsync(PaymentTransactionDTO? payment)
        {
            if (payment is not { CanCancel: true })
            {
                return;
            }

            var confirmed = await _dialogService.ConfirmAsync(
                "결제를 취소할까요?",
                $"{payment.DisplayPaymentMethod} {payment.Amount:N0}원 결제를 취소합니다. 취소한 결제는 되돌릴 수 없고, 필요하면 재결제해야 합니다.",
                "결제 취소",
                "닫기",
                destructive: true);
            if (!confirmed)
            {
                return;
            }

            try
            {
                var cancelled = await _orderService.CancelPaymentTransactionAsync(payment.PaymentTransactionId, "사용자 요청");
                if (cancelled)
                {
                    _toastService.Show($"{payment.DisplayPaymentMethod} {payment.Amount:N0}원 결제를 취소했습니다.");
                }
                else
                {
                    await _dialogService.AlertAsync("결제를 취소하지 못했습니다", "잠시 후 다시 시도하세요.", DialogTone.Warning);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제 취소 실패 - TransactionId: {TransactionId}", payment.PaymentTransactionId);
                await _dialogService.AlertAsync("결제를 취소하지 못했습니다", ex.Message, DialogTone.Danger);
            }

            await LoadPaymentHistoryAsync(payment.OrderId, keepLoaded: true);
        }

        /// <summary>Re-pays a cancelled transaction through the same payment overlay as the order screen.</summary>
        private async Task RetryPaymentAsync(PaymentTransactionDTO? payment)
        {
            var order = SelectedOrder;
            if (payment is not { CanRetry: true } || order == null)
            {
                return;
            }

            var paymentViewModel = _containerProvider.Resolve<PaymentViewModel>();
            paymentViewModel.DialogTitle = "재결제";
            paymentViewModel.Order = new OrderDTO
            {
                OrderId = order.OrderId,
                OrderNumber = order.OrderNumber,
                TableName = order.TableName ?? string.Empty,
                TotalAmount = payment.Amount
            };

            var outcome = await _dialogService.ShowAsync(paymentViewModel) as PaymentOutcome;
            if (outcome is null)
            {
                return;
            }

            try
            {
                await _orderService.RetryPaymentAsync(payment.PaymentTransactionId, outcome.Method, outcome.PaymentKey, outcome.TransactionId);
                var method = outcome.Method == "Cash" ? "현금" : "카드";
                _toastService.Show($"{method} {outcome.Amount:N0}원으로 재결제했습니다.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "재결제 실패 - TransactionId: {TransactionId}", payment.PaymentTransactionId);
                await _dialogService.AlertAsync("재결제하지 못했습니다", ex.Message, DialogTone.Danger);
            }

            await LoadPaymentHistoryAsync(payment.OrderId, keepLoaded: true);
        }

        private async Task RetrySyncAsync(PaymentTransactionDTO? payment)
        {
            if (payment is not { NeedsSync: true })
            {
                return;
            }

            var synced = await _paymentSyncService.RetryTransactionAsync(payment.PaymentTransactionId);
            _toastService.Show(synced ? "동기화 상태를 다시 맞췄습니다." : "동기화에 실패했습니다. 잠시 후 다시 시도하세요.",
                synced ? ToastKind.Success : ToastKind.Error);
            await LoadPaymentHistoryAsync(payment.OrderId, keepLoaded: true);
        }

        #region INavigationAware
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            // 화면에 들어올 때 현재 필터로 바로 조회 (UI 스레드에서 실행).
            // 영업일이 넘어갔거나 마감 시각 설정이 바뀌었을 수 있으니 오늘·어제·이번 주는 날짜부터 다시 맞춘다.
            ApplyPeriodDates();
            _ = LoadPaymentHistoryAsync();
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
        #endregion
    }

    public enum PaymentRowState
    {
        Paid,
        Repaid,
        Cancelled,
        SyncFailed
    }

    /// <summary>List row with a payment-level status (the order status alone hides cancellations).</summary>
    public sealed class PaymentHistoryRow
    {
        public PaymentHistoryRow(PaymentHistoryDTO order, bool showDate)
        {
            Order = order;

            // 목록은 결제 시각으로 거르고 정렬하므로 표시도 결제 시각이다. 주문한 날과 결제한 날이 다르면
            // 하루만 조회해도 날짜를 붙여, 전날 주문이 오늘 시각처럼 읽히지 않게 한다.
            var paidAt = order.PaidAt ?? order.OrderDate;
            var crossesDay = paidAt.Date != order.OrderDate.Date;
            // 한국어 로캘은 날짜 구분자를 '-'로 바꾸므로 형식을 고정한다.
            TimeText = paidAt.ToString(showDate || crossesDay ? "M/d HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
            DetailTimeText = order.PaidAt is { } paid
                ? $"주문 {order.OrderDate:yyyy-MM-dd HH:mm} · 결제 {paid:yyyy-MM-dd HH:mm}"
                : $"주문 {order.OrderDate:yyyy-MM-dd HH:mm}";
        }

        public PaymentHistoryDTO Order { get; }

        /// <summary>목록 행의 결제 시각.</summary>
        public string TimeText { get; }

        /// <summary>상세 머리줄의 주문 시각과 결제 시각.</summary>
        public string DetailTimeText { get; }

        public PaymentRowState State
        {
            get
            {
                if (Order.HasSyncError)
                {
                    return PaymentRowState.SyncFailed;
                }

                if (Order.PaidAmount == 0 && Order.CancelledAmount > 0)
                {
                    return PaymentRowState.Cancelled;
                }

                return Order.CancelledAmount > 0 ? PaymentRowState.Repaid : PaymentRowState.Paid;
            }
        }

        public string StateText => State switch
        {
            PaymentRowState.SyncFailed => "동기화 실패",
            PaymentRowState.Cancelled => "취소됨",
            PaymentRowState.Repaid => "재결제",
            _ => "결제 완료"
        };
    }
}
