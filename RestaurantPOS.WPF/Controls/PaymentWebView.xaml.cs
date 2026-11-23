using Microsoft.Web.WebView2.Core;
using RestaurantPOS.WPF.Infrastructure.Payments;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Serilog;

namespace RestaurantPOS.WPF.Controls
{
    /// <summary>
    /// 로컬 승인 서버의 결제 페이지(토스 v2 카드 결제창)를 띄우고, 서버 origin의 성공·실패 주소로 돌아오는 결과를 가로챈다.
    /// 결제 키가 담긴 주소의 쿼리는 로그에 남기지 않는다.
    /// </summary>
    public partial class PaymentWebView : System.Windows.Controls.UserControl
    {
        public event EventHandler<PaymentResultEventArgs>? PaymentCompleted;
        public event EventHandler? PaymentCancelled;

        private Uri? _pageUrl;
        private Uri? _serverOrigin;
        private bool _isInitialized;
        private bool _navigationCancelledIntentionally;

        public PaymentWebView()
        {
            InitializeComponent();
        }

        private async Task InitializeWebView()
        {
            // 사용자 데이터 폴더를 앱 전용 위치에 둔다(실행 폴더에 쓰기 권한이 없어도 동작).
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RestaurantPOS", "WebView2_UserData");
            Directory.CreateDirectory(userDataFolder);

            var environment = await CoreWebView2Environment.CreateAsync(browserExecutableFolder: null, userDataFolder: userDataFolder);
            await PaymentWebView2.EnsureCoreWebView2Async(environment);

            var settings = PaymentWebView2.CoreWebView2.Settings;
            settings.IsWebMessageEnabled = true;
            settings.IsScriptEnabled = true;
            settings.IsStatusBarEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = true;
#if DEBUG
            settings.AreDevToolsEnabled = true;
#else
            settings.AreDevToolsEnabled = false;
#endif

            PaymentWebView2.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            PaymentWebView2.CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            PaymentWebView2.NavigationStarting += OnNavigationStarting;
            PaymentWebView2.NavigationCompleted += OnNavigationCompleted;
        }

        /// <summary>결제 페이지로 이동한다. 결과는 <see cref="PaymentCompleted"/> 또는 <see cref="PaymentCancelled"/>로 알린다.</summary>
        public async Task InitializePayment(Uri pageUrl, Uri serverOrigin)
        {
            _pageUrl = pageUrl;
            _serverOrigin = serverOrigin;
            _navigationCancelledIntentionally = false;
            Log.Information("결제창 열기 {Origin}{Path}", serverOrigin.GetLeftPart(UriPartial.Authority), pageUrl.AbsolutePath);

            try
            {
                ShowLoading("결제창을 준비하고 있습니다...");
                if (!_isInitialized)
                {
                    await InitializeWebView();
                    _isInitialized = true;
                }

                PaymentWebView2.CoreWebView2.Navigate(pageUrl.AbsoluteUri);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "결제창 초기화 실패");
                ShowError($"결제창을 열지 못했습니다: {ex.Message}");
            }
        }

        private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (_serverOrigin == null)
                return;

            var redirect = PaymentRedirect.Parse(_serverOrigin, e.Uri);
            if (redirect == null)
            {
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
                    Log.Debug("결제창 이동 {Host}", uri.Host);
                return;
            }

            // 서버의 안내 페이지까지 가지 않고 여기서 결과를 받는다.
            _navigationCancelledIntentionally = true;
            e.Cancel = true;
            Log.Information("결제창 결과 {Kind} {Code}", redirect.Kind, redirect.ErrorCode);
            switch (redirect.Kind)
            {
                case PaymentRedirectKind.Success:
                    PaymentCompleted?.Invoke(this, new PaymentResultEventArgs
                    {
                        IsSuccess = true,
                        PaymentKey = redirect.PaymentKey!,
                        OrderId = redirect.OrderId!,
                        Amount = redirect.Amount
                    });
                    break;
                case PaymentRedirectKind.Cancelled:
                    PaymentCancelled?.Invoke(this, EventArgs.Empty);
                    break;
                default:
                    PaymentCompleted?.Invoke(this, new PaymentResultEventArgs
                    {
                        IsSuccess = false,
                        ErrorCode = redirect.ErrorCode,
                        ErrorMessage = redirect.ErrorMessage
                    });
                    break;
            }
        }

        private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess)
            {
                ShowWebView();
                return;
            }

            if (_navigationCancelledIntentionally)
                return;

            Log.Error("결제창 페이지 로드 실패 {Status} {HttpStatus}", e.WebErrorStatus, e.HttpStatusCode);
            ShowError(e.HttpStatusCode > 0
                ? $"결제 페이지가 오류를 돌려줬습니다(HTTP {e.HttpStatusCode})."
                : $"로컬 승인 서버의 결제 페이지를 불러오지 못했습니다({e.WebErrorStatus}).");
        }

        private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            // 승인 서버가 준 페이지의 메시지만 받는다.
            if (_serverOrigin == null || !PaymentRedirect.IsSameOrigin(_serverOrigin, e.Source))
            {
                Log.Warning("다른 출처의 결제창 메시지를 무시합니다.");
                return;
            }

            try
            {
                using var message = JsonDocument.Parse(e.TryGetWebMessageAsString());
                var root = message.RootElement;
                var action = root.TryGetProperty("action", out var value) ? value.GetString() : null;
                switch (action)
                {
                    case "paymentCancelled":
                        Log.Information("결제창 취소 {Code}", root.TryGetProperty("code", out var cancelCode) ? cancelCode.GetString() : null);
                        PaymentCancelled?.Invoke(this, EventArgs.Empty);
                        break;
                    case "paymentFailed":
                        var code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
                        var text = root.TryGetProperty("message", out var m) ? m.GetString() : null;
                        Log.Warning("결제창 오류 {Code}", code);
                        PaymentCompleted?.Invoke(this, new PaymentResultEventArgs
                        {
                            IsSuccess = false,
                            ErrorCode = code,
                            ErrorMessage = string.IsNullOrWhiteSpace(text) ? "결제창을 열지 못했습니다." : text
                        });
                        break;
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                Log.Error(ex, "결제창 메시지 처리 실패");
            }
        }

        // 카드사 인증 등에서 결제창이 새 창을 열면 WebView2 기본 창으로 띄운다(opener 연결 유지).
        private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            Log.Information("결제창 새 창 요청 {Host} 사용자 동작={UserInitiated}",
                Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) ? uri.Host : "(알 수 없음)", e.IsUserInitiated);
        }

        private void ShowLoading(string message)
        {
            LoadingOverlay.Message = message;
            LoadingOverlay.Visibility = Visibility.Visible;
            PaymentWebView2.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }

        private void ShowWebView()
        {
            LoadingOverlay.Visibility = Visibility.Collapsed;
            PaymentWebView2.Visibility = Visibility.Visible;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }

        private void ShowError(string message)
        {
            Log.Error("PaymentWebView ShowError: {Message}", message);
            ErrorMessage.Text = message;
            LoadingOverlay.Visibility = Visibility.Collapsed;
            PaymentWebView2.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Visible;
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs e)
        {
            if (_pageUrl != null && _serverOrigin != null)
            {
                await InitializePayment(_pageUrl, _serverOrigin);
            }
        }
    }

    public class PaymentResultEventArgs : EventArgs
    {
        public string PaymentKey { get; set; } = string.Empty;
        public string OrderId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public bool IsSuccess { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
