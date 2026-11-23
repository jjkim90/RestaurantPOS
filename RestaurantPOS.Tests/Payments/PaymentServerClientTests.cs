using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using RestaurantPOS.Tests.PaymentServer;
using RestaurantPOS.WPF.Infrastructure.Payments;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace RestaurantPOS.Tests.Payments;

/// <summary>
/// 앱의 결제 API(토스 모드): 앱 → 승인 서버(테스트 프로세스 안) → 가짜 토스 API까지 실제로 보내 변환·오류 전달·로그 비밀값을 확인한다.
/// </summary>
public sealed class PaymentServerClientTests : IAsyncLifetime
{
    private const string PaymentKey = "tgen_client_payment_marker";
    private const string OrderId = "T20261123-0001-0123456789abcdef";
    private const string ResponseSecret = "ps_client_response_marker";

    private readonly CapturingLoggerProvider _serverLogs = new();
    private readonly MemorySink _appLogs = new();
    private Serilog.Core.Logger _logger = null!;
    private FakeTossApi _toss = null!;
    private WebApplication _server = null!;
    private PaymentServerProcess _process = null!;
    private PaymentServerClient _client = null!;

    public async Task InitializeAsync()
    {
        _logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(_appLogs).CreateLogger();
        _toss = await FakeTossApi.StartAsync();
        var settings = PaymentServerTestHost.Keys();
        settings["TossPayments:BaseUrl"] = _toss.BaseAddress.ToString();
        var (app, address) = await PaymentServerTestHost.StartAsync(settings, builder => builder.Logging.AddProvider(_serverLogs));
        _server = app;
        // 이미 응답하는 승인 서버를 재사용하므로 실행 파일은 띄우지 않는다.
        _process = new PaymentServerProcess(new PaymentServerOptions { BaseAddress = address, ExecutablePath = MissingExecutable() }, _logger);
        _client = new PaymentServerClient(_process, _logger);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        _process.Dispose();
        await _server.DisposeAsync();
        await _toss.DisposeAsync();
        _logger.Dispose();
    }

    private static string MissingExecutable() => Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}", PaymentServerOptions.ExecutableName);

    private static string TossPayment(string status, decimal balance) => $$"""
        {"paymentKey":"{{PaymentKey}}","orderId":"{{OrderId}}","status":"{{status}}","lastTransactionKey":"txrd_client",
         "requestedAt":"2026-11-23T12:17:50+09:00","approvedAt":"2026-11-23T12:18:14+09:00","totalAmount":8000,"balanceAmount":{{balance}},
         "method":"카드","secret":"{{ResponseSecret}}","card":{"number":"43301234****123*"} }
        """;

    private void AssertNoSecretsInLogs()
    {
        var logs = string.Join("\n", _appLogs.Messages.Concat(_serverLogs.Messages));
        Assert.DoesNotContain(PaymentServerTestHost.SecretKey, logs);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(PaymentServerTestHost.SecretKey + ":")), logs);
        Assert.DoesNotContain(PaymentKey, logs);
        Assert.DoesNotContain(ResponseSecret, logs);
    }

    [Fact]
    public async Task 승인은_승인_서버를_거쳐_토스로_가고_앱이_쓰는_필드로_돌아온다()
    {
        _toss.Body = TossPayment("DONE", 8000);

        var result = await _client.ConfirmPaymentAsync(PaymentKey, OrderId, 8000m);

        Assert.Equal(PaymentKey, result.PaymentKey);
        Assert.Equal(OrderId, result.OrderId);
        Assert.Equal("DONE", result.Status);
        Assert.Equal(8000m, result.TotalAmount);
        Assert.Equal(8000m, result.BalanceAmount);
        Assert.Equal("txrd_client", result.LastTransactionKey);
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 12, 18, 14, TimeSpan.FromHours(9)).LocalDateTime, result.ApprovedAt);
        Assert.Equal(DateTimeKind.Local, result.ApprovedAt!.Value.Kind);
        Assert.Null(result.Secret);
        Assert.Null(result.Card);

        var request = Assert.Single(_toss.Requests);
        Assert.Equal("/v1/payments/confirm", request.Path);
        Assert.Equal(OrderId, request.IdempotencyKey);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(PaymentKey, body.RootElement.GetProperty("paymentKey").GetString());
        Assert.Equal(8000, body.RootElement.GetProperty("amount").GetInt64());
        Assert.Contains(_appLogs.Messages, m => m.Contains(OrderId));
        AssertNoSecretsInLogs();
    }

    [Fact]
    public async Task 조회와_취소도_승인_서버로_보낸다()
    {
        _toss.Body = TossPayment("DONE", 8000);
        Assert.Equal("DONE", (await _client.GetPaymentAsync(PaymentKey)).Status);

        _toss.Body = TossPayment("CANCELED", 0);
        var cancelled = await _client.CancelPaymentAsync(PaymentKey, "고객 요청", 8000m);

        Assert.Equal("CANCELED", cancelled.Status);
        Assert.Equal(0m, cancelled.BalanceAmount);
        var requests = _toss.Requests.ToArray();
        Assert.Equal(["GET", "POST"], requests.Select(r => r.Method));
        Assert.Equal($"/v1/payments/{PaymentKey}", requests[0].Path);
        Assert.Equal($"/v1/payments/{PaymentKey}/cancel", requests[1].Path);
        using var body = JsonDocument.Parse(requests[1].Body);
        Assert.Equal("고객 요청", body.RootElement.GetProperty("cancelReason").GetString());
        Assert.Equal(8000, body.RootElement.GetProperty("cancelAmount").GetInt64());
        AssertNoSecretsInLogs();
    }

    [Fact]
    public async Task 토스_오류는_코드와_메시지를_그대로_전달한다()
    {
        _toss.StatusCode = 403;
        _toss.Body = """{"code":"REJECT_CARD_COMPANY","message":"카드사에서 거절했습니다."}""";

        var error = await Assert.ThrowsAsync<PaymentServerException>(() => _client.ConfirmPaymentAsync(PaymentKey, OrderId, 8000m));

        Assert.Equal("REJECT_CARD_COMPANY", error.Code);
        Assert.Equal("결제 승인 실패: 카드사에서 거절했습니다.", error.Message);
        AssertNoSecretsInLogs();
    }

    [Fact]
    public async Task 승인_서버가_거부한_요청도_코드와_메시지를_전달한다()
    {
        var error = await Assert.ThrowsAsync<PaymentServerException>(() => _client.ConfirmPaymentAsync(PaymentKey, "short", 8000m));

        Assert.Equal("INVALID_REQUEST", error.Code);
        Assert.StartsWith("결제 승인 실패: ", error.Message);
        Assert.Empty(_toss.Requests);
    }

    [Fact]
    public async Task 승인_서버를_띄울_수_없으면_이유와_함께_연결할_수_없다고_알린다()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var closed = new Uri($"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/");
        probe.Stop();
        using var process = new PaymentServerProcess(new PaymentServerOptions { BaseAddress = closed, ExecutablePath = MissingExecutable() }, _logger);
        using var client = new PaymentServerClient(process, _logger);

        var error = await Assert.ThrowsAsync<PaymentServerException>(() => client.CancelPaymentAsync(PaymentKey, "요청", 8000m));

        Assert.Equal(PaymentServerException.Unreachable, error.Code);
        Assert.Contains("로컬 승인 서버에 연결할 수 없습니다", error.Message);
        Assert.Contains("실행 파일을 찾지 못했습니다", error.Message);
        Assert.Empty(_toss.Requests);
    }

    private sealed class MemorySink : ILogEventSink
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

        public IEnumerable<string> Messages => _messages;

        public void Emit(LogEvent logEvent) => _messages.Enqueue(logEvent.RenderMessage() + (logEvent.Exception == null ? string.Empty : " " + logEvent.Exception));
    }
}
