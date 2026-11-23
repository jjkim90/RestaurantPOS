using System.Collections.ObjectModel;
using Prism.Regions;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Theming;

namespace RestaurantPOS.Tests.Infrastructure
{
    /// <summary>확인 창에 미리 정한 답을 돌려주고, 띄운 창을 기록하는 대역.</summary>
    public sealed class FakeDialogService : IAppDialogService
    {
        public ObservableCollection<DialogRequest> Dialogs { get; } = new();

        /// <summary>ConfirmAsync가 차례로 돌려줄 답. 비어 있으면 false(취소).</summary>
        public Queue<bool> ConfirmAnswers { get; } = new();

        public List<string> Confirms { get; } = new();

        public List<string> Alerts { get; } = new();

        public Task<bool> ConfirmAsync(string title, string message, string confirmText = "확인", string cancelText = "취소", bool destructive = false)
        {
            Confirms.Add(title);
            return Task.FromResult(ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue());
        }

        public Task AlertAsync(string title, string message, DialogTone tone = DialogTone.Info, string closeText = "확인")
        {
            Alerts.Add(title);
            return Task.CompletedTask;
        }

        /// <summary>ShowAsync가 차례로 돌려줄 결과. 비어 있으면 null(닫기).</summary>
        public Queue<object?> ShowResults { get; } = new();

        /// <summary>ShowAsync로 띄운 내용(뷰모델).</summary>
        public List<object> Shown { get; } = new();

        public Task<object?> ShowAsync(object content, bool closeOnEscape = true)
        {
            Shown.Add(content);
            return Task.FromResult(ShowResults.Count > 0 ? ShowResults.Dequeue() : null);
        }

        public bool CancelTop() => false;
    }

    /// <summary>토스트 문구를 기록하는 대역.</summary>
    public sealed class FakeToastService : IToastService
    {
        public ObservableCollection<ToastItem> Toasts { get; } = new();

        public List<(string Message, ToastKind Kind)> Shown { get; } = new();

        /// <summary>동작 버튼이 달린 알림(문구, 버튼 글자, 눌렀을 때 실행할 일).</summary>
        public List<(string Message, string ActionText, Action Action)> Actions { get; } = new();

        public void Show(string message, ToastKind kind = ToastKind.Success, TimeSpan? duration = null) => Shown.Add((message, kind));

        public void Show(string message, ToastKind kind, string actionText, Action action, TimeSpan? duration = null)
        {
            Shown.Add((message, kind));
            Actions.Add((message, actionText, action));
        }
    }

    /// <summary>테스트 DB에서 바로 읽는 메뉴 캐시.</summary>
    public sealed class FakeMenuCacheService : IMenuCacheService
    {
        private readonly SqliteTestDatabase _database;

        public FakeMenuCacheService(SqliteTestDatabase database)
        {
            _database = database;
        }

        public Task<IEnumerable<Category>> GetCategoriesAsync()
        {
            using var context = _database.CreateContext();
            return Task.FromResult<IEnumerable<Category>>(context.Categories.OrderBy(c => c.DisplayOrder).ToList());
        }

        public Task<IEnumerable<MenuItem>> GetMenuItemsByCategoryAsync(int categoryId)
        {
            using var context = _database.CreateContext();
            return Task.FromResult<IEnumerable<MenuItem>>(context.MenuItems.Where(m => m.CategoryId == categoryId).OrderBy(m => m.ItemName).ToList());
        }

        public void InvalidateCache()
        {
        }

        public void InvalidateCategoryCache(int categoryId)
        {
        }
    }

    /// <summary>정해 둔 결과를 바로 돌려주는 카드 결제 대역.</summary>
    public sealed class FakeCardPaymentUi : ICardPaymentUi
    {
        public CardPaymentResult Result { get; set; } = CardPaymentResult.Success("demo_pay_test", "demo_tx_test");

        public int Requests { get; private set; }

        public bool IsAvailable => true;

        public string UnavailableReason => string.Empty;

        public string ProviderName => "테스트 카드";

        public string Description => "테스트용 카드 결제";

        public string ProcessingMessage => "승인 중";

        public bool IsDemo => true;

        public string? TestNotice { get; set; }

        public Task<CardPaymentResult> RequestAsync(OrderDTO order, decimal amount)
        {
            Requests++;
            return Task.FromResult(Result);
        }
    }

    /// <summary>
    /// Prism NavigationContext는 내비게이션 서비스와 영역이 없으면 전달한 매개변수를 버리므로, 화면 진입을 흉내 낼 때 쓴다.
    /// </summary>
    public sealed class FakeRegionNavigationService : IRegionNavigationService
    {
        public IRegion Region { get; set; } = new Region();

        public IRegionNavigationJournal Journal => throw new NotSupportedException();

        public event EventHandler<RegionNavigationEventArgs> Navigating { add { } remove { } }

        public event EventHandler<RegionNavigationEventArgs> Navigated { add { } remove { } }

        public event EventHandler<RegionNavigationFailedEventArgs> NavigationFailed { add { } remove { } }

        public void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback)
        {
        }

        public void RequestNavigate(Uri target, Action<NavigationResult> navigationCallback, NavigationParameters navigationParameters)
        {
        }
    }

    /// <summary>파일에 쓰지 않는 환경설정. 저장 횟수만 센다.</summary>
    public sealed class FakeUserPreferences : IUserPreferences
    {
        public AppTheme Theme { get; set; }

        public PrintMode? PrintMode { get; set; }

        public int BusinessDayCutoffHour { get; set; } = 5;

        public int ElapsedWarningMinutes { get; set; } = 30;

        public string? StoreName { get; set; }

        public string? StorePhone { get; set; }

        public int SaveCount { get; private set; }

        public void Save() => SaveCount++;
    }

    /// <summary>
    /// 정해 둔 현지 시각을 돌려주는 시계. 표준 시간대를 UTC로 두어 GetLocalNow()가 넣은 값 그대로 나온다.
    /// </summary>
    public sealed class FixedTimeProvider : TimeProvider
    {
        public FixedTimeProvider(DateTime localNow)
        {
            LocalNow = localNow;
        }

        public DateTime LocalNow { get; set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(LocalNow, DateTimeKind.Utc));
    }

    public sealed class FakePaymentSyncService : IPaymentSyncService
    {
        public Task<int> ProcessFailedTransactionsAsync() => Task.FromResult(0);

        public Task<bool> RetryTransactionAsync(int paymentTransactionId) => Task.FromResult(true);

        public Task<int> GetFailedTransactionCountAsync() => Task.FromResult(0);

        public Task<bool> HasPendingTransactionsAsync() => Task.FromResult(false);

        public void StartBackgroundSync()
        {
        }

        public void StopBackgroundSync()
        {
        }
    }
}
