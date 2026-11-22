using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Time;
using RestaurantPOS.WPF.Modules.TableModule.Services;
using Serilog;
using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace RestaurantPOS.WPF.Modules.TableModule.ViewModels
{
    /// <summary>
    /// Table map: halls and takeout/delivery/waiting tables with live elapsed time and a sales summary.
    /// Table and hall editing lives in Settings.
    /// </summary>
    public class TableManagementViewModel : BindableBase, INavigationAware
    {
        private static readonly TimeSpan ElapsedRefreshInterval = TimeSpan.FromSeconds(30);

        private readonly ITableUIService _tableUIService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITableService _tableService;
        private readonly IPaymentHistoryService _paymentHistoryService;
        private readonly IToastService _toastService;
        private readonly IBusinessClock _clock;
        private readonly IUserPreferences _preferences;
        private readonly DispatcherTimer _elapsedTimer;
        private readonly SemaphoreSlim _loadDataSemaphore = new(1, 1);

        private SpaceViewModel? _selectedSpace;
        private bool _isSystemTablesMode;
        private int? _pendingSpaceId;
        private decimal _todaySales;

        public TableManagementViewModel(
            ITableUIService tableUIService,
            IUnitOfWork unitOfWork,
            ITableService tableService,
            IPaymentHistoryService paymentHistoryService,
            IToastService toastService,
            IBusinessClock clock,
            IUserPreferences preferences)
        {
            _clock = clock;
            _preferences = preferences;
            _tableUIService = tableUIService;
            _unitOfWork = unitOfWork;
            _tableService = tableService;
            _paymentHistoryService = paymentHistoryService;
            _toastService = toastService;

            TableClickCommand = new DelegateCommand<TableViewModel>(async table => await OnTableClickAsync(table));
            ShowSystemTablesCommand = new DelegateCommand(() => IsSystemTablesMode = true);
            NewSystemOrderCommand = new DelegateCommand<string>(async kind => await StartSystemOrderAsync(kind));
            SystemSections = new[]
            {
                new SystemSectionViewModel("포장", Wpf.Ui.Controls.SymbolRegular.ShoppingBag24),
                new SystemSectionViewModel("배달", Wpf.Ui.Controls.SymbolRegular.VehicleTruckProfile24),
                new SystemSectionViewModel("대기", Wpf.Ui.Controls.SymbolRegular.PersonClock24)
            };

            _elapsedTimer = new DispatcherTimer { Interval = ElapsedRefreshInterval };
            _elapsedTimer.Tick += (_, _) => RefreshElapsed();
            _elapsedTimer.Start();
        }

        public ObservableCollection<SpaceViewModel> Spaces { get; } = new();
        public ObservableCollection<TableViewModel> CurrentTables { get; } = new();
        /// <summary>포장·배달·대기 자리 전체(비어 있는 자리 포함). 건수와 금액 집계에 쓴다.</summary>
        public ObservableCollection<TableViewModel> SystemTables { get; } = new();

        /// <summary>
        /// 포장·배달·대기 구역. 자리를 미리 깔아 보여 주지 않고 진행 중인 주문만 보여 주며,
        /// 새 주문은 구역마다 있는 버튼으로 받는다(빈 자리를 다시 쓰거나 다음 번호를 만든다).
        /// </summary>
        public IReadOnlyList<SystemSectionViewModel> SystemSections { get; }

        public DelegateCommand<TableViewModel> TableClickCommand { get; }
        public DelegateCommand ShowSystemTablesCommand { get; }

        /// <summary>새 포장·배달·대기 주문을 받는다. 매개변수는 "포장", "배달", "대기".</summary>
        public DelegateCommand<string> NewSystemOrderCommand { get; }

        public SpaceViewModel? SelectedSpace
        {
            get => _selectedSpace;
            set
            {
                if (!SetProperty(ref _selectedSpace, value))
                {
                    return;
                }

                if (value != null)
                {
                    IsSystemTablesMode = false;
                }

                CurrentTables.Clear();
                foreach (var table in value?.Tables ?? Enumerable.Empty<TableViewModel>())
                {
                    CurrentTables.Add(table);
                }

                RaiseSummaryChanged();
            }
        }

        public bool IsSystemTablesMode
        {
            get => _isSystemTablesMode;
            set
            {
                if (!SetProperty(ref _isSystemTablesMode, value))
                {
                    return;
                }

                if (value)
                {
                    SelectedSpace = null;
                }

                RaiseSummaryChanged();
            }
        }

        // 상단 요약 세 값은 어느 탭을 보고 있든 매장 전체 기준이다. 구역별 숫자는 칩에 따로 붙인다.

        /// <summary>매장 테이블(모든 홀) 수. 포장·배달·대기 자리는 테이블이 아니므로 세지 않는다.</summary>
        public int TotalTableCount => Spaces.Sum(s => s.TableCount);

        /// <summary>사용 중인 매장 테이블 수(모든 홀).</summary>
        public int OccupiedCount => Spaces.Sum(s => s.OccupiedCount);

        /// <summary>진행 중인 포장·배달·대기 주문 수.</summary>
        public int SystemActiveCount => SystemTables.Count(t => t.IsOccupied);

        /// <summary>포장·배달·대기 칩의 글자. 진행 중인 주문이 있으면 건수를 붙인다.</summary>
        public string SystemChipText => SystemActiveCount > 0 ? $"포장·배달·대기 {SystemActiveCount}" : "포장·배달·대기";

        public bool HasNoTables => !IsSystemTablesMode && CurrentTables.Count == 0;

        /// <summary>Unpaid amount of every open order in all areas.</summary>
        public decimal OpenOrderAmount => Spaces.SelectMany(s => s.Tables).Concat(SystemTables).Sum(t => t.CurrentAmount);

        public decimal TodaySales
        {
            get => _todaySales;
            private set => SetProperty(ref _todaySales, value);
        }

        private async Task OnTableClickAsync(TableViewModel? table)
        {
            if (table != null)
            {
                await _tableUIService.ShowTableOptionsAsync(table);
            }
        }

        internal async Task StartSystemOrderAsync(string? kind)
        {
            if (string.IsNullOrEmpty(kind))
            {
                return;
            }

            try
            {
                var slot = await _tableService.GetOrCreateSystemSlotAsync(kind);
                await _tableUIService.MoveToOrderScreenAsync(slot.TableId);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "{Kind} 주문 자리를 준비하지 못했습니다.", kind);
                _toastService.Show($"{kind} 주문을 시작하지 못했습니다. 잠시 후 다시 시도하세요.", ToastKind.Error);
            }
        }

        private async Task LoadSpacesAndTablesAsync()
        {
            await _loadDataSemaphore.WaitAsync();
            try
            {
                var spaces = await _unitOfWork.SpaceRepository.Query()
                    .AsNoTracking()
                    .Where(s => s.IsActive || s.IsSystem)
                    .ToListAsync();

                var spaceTables = new Dictionary<int, List<TableViewModel>>();
                var allTables = await _tableService.GetTablesBySpacesAsync(spaces.Select(s => s.SpaceId).ToArray());
                var tablesBySpace = allTables.ToLookup(t => t.SpaceId);
                foreach (var space in spaces)
                {
                    spaceTables[space.SpaceId] = tablesBySpace[space.SpaceId]
                        .Select(dto => new TableViewModel(dto, () => _clock.Now, _preferences.ElapsedWarningMinutes))
                        .OrderBy(t => t.TableNumber)
                        .ToList();
                }

                // 오늘 매출은 결제 내역의 '오늘'과 같은 영업일 범위로 센다.
                var today = _clock.Today;
                var todayFilter = new PaymentHistoryFilterDTO
                {
                    StartDate = _clock.StartOf(today),
                    EndDate = _clock.EndOf(today)
                };
                var todaySales = await _paymentHistoryService.GetTotalSalesAsync(todayFilter);

                await OnUiThreadAsync(() =>
                {
                    // 포장·배달 주문 화면에서 돌아오면 포장·배달·대기 탭으로 돌아온다(예전에는 첫 홀로 갔다).
                    var cameFromSystemSpace = _pendingSpaceId is { } pending && spaces.Any(s => s.IsSystem && s.SpaceId == pending);
                    var restoreSpaceId = _pendingSpaceId ?? SelectedSpace?.SpaceId;
                    var restoreSystemMode = cameFromSystemSpace || (IsSystemTablesMode && _pendingSpaceId is null);
                    _pendingSpaceId = null;

                    Spaces.Clear();
                    SystemTables.Clear();

                    foreach (var space in spaces.OrderBy(s => s.SpaceId))
                    {
                        var tables = spaceTables[space.SpaceId];
                        if (space.IsSystem)
                        {
                            foreach (var table in tables)
                            {
                                SystemTables.Add(table);
                            }
                        }
                        else
                        {
                            Spaces.Add(new SpaceViewModel(space, tables));
                        }
                    }

                    foreach (var section in SystemSections)
                    {
                        section.Show(SystemTables.Where(t => t.IsOccupied && t.DisplayName.StartsWith(section.Kind + "-")));
                    }

                    TodaySales = todaySales;
                    if (restoreSystemMode)
                    {
                        IsSystemTablesMode = true;
                    }
                    else
                    {
                        SelectedSpace = Spaces.FirstOrDefault(s => s.SpaceId == restoreSpaceId) ?? Spaces.FirstOrDefault();
                    }

                    RaiseSummaryChanged();
                });
            }
            catch (Exception ex)
            {
                Log.Error(ex, "테이블 목록을 불러오지 못했습니다.");
                await OnUiThreadAsync(
                    () => _toastService.Show("테이블 목록을 불러오지 못했습니다. 잠시 후 다시 시도하세요.", ToastKind.Error));
            }
            finally
            {
                _loadDataSemaphore.Release();
            }
        }

        /// <summary>UI 스레드에서 실행한다. 이미 UI 스레드이거나 WPF 앱이 없으면(테스트) 바로 실행한다.</summary>
        private static Task OnUiThreadAsync(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return Task.CompletedTask;
            }

            return dispatcher.InvokeAsync(action).Task;
        }

        private void RefreshElapsed()
        {
            foreach (var table in Spaces.SelectMany(s => s.Tables).Concat(SystemTables))
            {
                table.RefreshElapsed();
            }
        }

        private void RaiseSummaryChanged()
        {
            RaisePropertyChanged(nameof(TotalTableCount));
            RaisePropertyChanged(nameof(OccupiedCount));
            RaisePropertyChanged(nameof(SystemActiveCount));
            RaisePropertyChanged(nameof(SystemChipText));
            RaisePropertyChanged(nameof(HasNoTables));
            RaisePropertyChanged(nameof(OpenOrderAmount));
        }

        #region INavigationAware
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            if (navigationContext.Parameters.ContainsKey("spaceId"))
            {
                var spaceId = navigationContext.Parameters.GetValue<int>("spaceId");
                _pendingSpaceId = spaceId > 0 ? spaceId : null;
            }

            // 테이블 화면에 들어올 때마다 최신 상태로 새로고침
            LoadingTask = Task.Run(LoadSpacesAndTablesAsync);
        }

        /// <summary>마지막 화면 진입 때 시작한 불러오기(테스트에서 끝날 때까지 기다릴 때 쓴다).</summary>
        internal Task? LoadingTask { get; private set; }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
        #endregion
    }

    /// <summary>포장·배달·대기 가운데 한 구역: 진행 중인 주문 카드와 "새 주문" 버튼.</summary>
    public sealed class SystemSectionViewModel : BindableBase
    {
        public SystemSectionViewModel(string kind, Wpf.Ui.Controls.SymbolRegular symbol)
        {
            Kind = kind;
            Symbol = symbol;
        }

        /// <summary>"포장", "배달", "대기". 자리 이름의 앞부분이기도 하다(포장-1).</summary>
        public string Kind { get; }

        public Wpf.Ui.Controls.SymbolRegular Symbol { get; }

        public string NewOrderText => $"새 {Kind} 주문";

        public string EmptyText => $"진행 중인 {Kind} 주문이 없습니다.";

        /// <summary>진행 중인 주문만 담는다. 비어 있는 자리는 화면에 깔지 않는다.</summary>
        public ObservableCollection<TableViewModel> Tables { get; } = new();

        public bool HasTables => Tables.Count > 0;

        public string CountText => HasTables ? $"진행 중 {Tables.Count}건" : string.Empty;

        public void Show(IEnumerable<TableViewModel> activeTables)
        {
            Tables.Clear();
            foreach (var table in activeTables)
            {
                Tables.Add(table);
            }

            RaisePropertyChanged(nameof(HasTables));
            RaisePropertyChanged(nameof(CountText));
        }
    }

    public class SpaceViewModel : BindableBase
    {
        private readonly Core.Entities.Space _space;

        public SpaceViewModel(Core.Entities.Space space, List<TableViewModel> tables)
        {
            _space = space;
            Tables = tables;
        }

        public int SpaceId => _space.SpaceId;
        public string SpaceName => _space.SpaceName;
        public bool IsSystem => _space.IsSystem;
        public bool IsActive => _space.IsActive;
        public List<TableViewModel> Tables { get; }
        public int TableCount => Tables?.Count ?? 0;

        /// <summary>이 구역에서 사용 중인 테이블 수.</summary>
        public int OccupiedCount => Tables?.Count(t => t.IsOccupied) ?? 0;

        /// <summary>구역 칩의 글자. "홀 5/10"처럼 그 구역의 사용 수를 함께 보여 준다.</summary>
        public string ChipText => $"{SpaceName} {OccupiedCount}/{TableCount}";
        public DateTime CreatedAt => _space.CreatedAt;
    }

    /// <summary>How long an occupied table has been seated, used to escalate the card color.</summary>
    public enum ElapsedLevel
    {
        None,
        Normal,
        Warning,
        Critical
    }

    public class TableViewModel : BindableBase
    {
        /// <summary>경과 시간이 주황으로 바뀌는 기본 분. 빨강은 그 두 배다.</summary>
        public const int DefaultWarningMinutes = 30;

        private readonly Core.Entities.Table _table;
        private readonly decimal _currentAmount;
        private readonly DateTime? _occupiedSince;
        private readonly DateTime? _lastOrderAt;
        private readonly List<OrderDetailDto> _orderDetails = new();
        private readonly Func<DateTime> _now = () => DateTime.Now;
        private readonly int _warningMinutes = DefaultWarningMinutes;

        public TableViewModel(Core.Entities.Table table)
        {
            _table = table;
        }

        public TableViewModel(TableDto tableDto)
        {
            _table = new Core.Entities.Table
            {
                TableId = tableDto.TableId,
                SpaceId = tableDto.SpaceId,
                TableName = tableDto.TableName,
                TableNumber = tableDto.TableNumber,
                TableStatus = tableDto.TableStatus,
                IsEditable = tableDto.IsEditable,
                CreatedAt = tableDto.CreatedAt,
                UpdatedAt = tableDto.UpdatedAt
            };
            _currentAmount = tableDto.CurrentOrderAmount;
            _occupiedSince = tableDto.OccupiedSince;
            _lastOrderAt = tableDto.LastOrderAt;
            _orderDetails = tableDto.CurrentOrderDetails ?? new List<OrderDetailDto>();
        }

        /// <summary>
        /// 테이블 화면용. 현재 시각과 경과 시간 알림 기준(주황이 되는 분, 0이면 끔)을 받아 카드 색과 글자를 정한다.
        /// </summary>
        public TableViewModel(TableDto tableDto, Func<DateTime> now, int warningMinutes)
            : this(tableDto)
        {
            _now = now;
            _warningMinutes = Math.Max(0, warningMinutes);
        }

        public int TableId => _table.TableId;
        public int TableNumber => _table.TableNumber;
        public string DisplayName => _table.TableName;
        public string TableStatus => _table.TableStatus.ToString();

        public bool IsAvailable => _table.TableStatus == Core.Enums.TableStatus.Available;
        public bool IsOccupied => _table.TableStatus == Core.Enums.TableStatus.Occupied;

        /// <summary>포장·배달·대기 자리(시스템이 관리하는 자리)인지. 테이블이 아니므로 상태를 부르는 말이 다르다.</summary>
        public bool IsSystemSlot => !_table.IsEditable;

        public string StatusText => _table.TableStatus switch
        {
            Core.Enums.TableStatus.Available => IsSystemSlot ? "비어 있음" : "빈 테이블",
            Core.Enums.TableStatus.Occupied => IsSystemSlot ? "접수" : "사용중",
            Core.Enums.TableStatus.Reserved => "예약됨",
            Core.Enums.TableStatus.Cleaning => "정리중",
            _ => "알 수 없음"
        };

        public decimal CurrentAmount => _currentAmount;
        public List<OrderDetailDto> OrderDetails => _orderDetails;

        /// <summary>Total quantity of ordered items.</summary>
        public int ItemCount => _orderDetails.Sum(d => d.Quantity);

        /// <summary>
        /// 카드의 메뉴 한 줄. 메뉴 가짓수는 '종', 수량은 '개'로 단위를 나눠 "김치찌개 외 2종 · 5개"처럼 적는다.
        /// 한 가지뿐이면 "김치찌개 2개". 같은 메뉴를 추가 주문해 행이 여러 개여도 한 종으로 센다.
        /// </summary>
        public string MenuSummary
        {
            get
            {
                if (_orderDetails.Count == 0)
                {
                    return string.Empty;
                }

                var names = _orderDetails.Select(d => d.MenuItemName).Distinct().ToList();
                return names.Count == 1
                    ? $"{names[0]} {ItemCount}개"
                    : $"{names[0]} 외 {names.Count - 1}종 · {ItemCount}개";
            }
        }

        public int ElapsedMinutes => IsOccupied && _occupiedSince.HasValue
            ? Math.Max(0, (int)(_now() - _occupiedSince.Value).TotalMinutes)
            : 0;

        public string ElapsedText => FormatMinutes(ElapsedMinutes);

        /// <summary>
        /// 추가 주문이 있었으면 "추가 12분 전"(마지막으로 주방에 보낸 뒤 지난 시간). 오래 앉아 있는 것과 주문이 끊긴 것을 구분해 준다.
        /// 첫 주문 뒤로 추가 주문이 없으면 비운다(첫 주문을 보낸 시각과 2분 안쪽이면 같은 주문으로 본다).
        /// </summary>
        public string LastOrderText
        {
            get
            {
                if (!IsOccupied || !_occupiedSince.HasValue || !_lastOrderAt.HasValue
                    || (_lastOrderAt.Value - _occupiedSince.Value).TotalMinutes < 2)
                {
                    return string.Empty;
                }

                var minutes = Math.Max(0, (int)(_now() - _lastOrderAt.Value).TotalMinutes);
                return $" · 추가 {FormatMinutes(minutes)} 전";
            }
        }

        private static string FormatMinutes(int minutes) =>
            minutes < 60 ? $"{minutes}분" : $"{minutes / 60}시간 {minutes % 60}분";

        public ElapsedLevel ElapsedLevel
        {
            get
            {
                if (!IsOccupied)
                {
                    return ElapsedLevel.None;
                }

                // 알림을 껐으면(0) 색을 바꾸지 않는다. 빨강은 주황 기준의 두 배다.
                if (_warningMinutes <= 0)
                {
                    return ElapsedLevel.Normal;
                }

                var minutes = ElapsedMinutes;
                return minutes >= _warningMinutes * 2 ? ElapsedLevel.Critical
                    : minutes >= _warningMinutes ? ElapsedLevel.Warning
                    : ElapsedLevel.Normal;
            }
        }

        public void RefreshElapsed()
        {
            RaisePropertyChanged(nameof(ElapsedMinutes));
            RaisePropertyChanged(nameof(ElapsedText));
            RaisePropertyChanged(nameof(ElapsedLevel));
            RaisePropertyChanged(nameof(LastOrderText));
        }
    }
}
