using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using RestaurantPOS.PaymentServer;

namespace RestaurantPOS.Tests.PaymentServer;

/// <summary>승인·조회·취소 대행: 토스 요청 형식, 응답 변환, 오류 전달, 응답·로그의 비밀값 차단(A2).</summary>
public sealed class PaymentApiTests : IAsyncLifetime
{
    private const string PaymentKey = "tgen_payment_key_marker";
    private const string OrderId = "T20261123-0001-0123456789abcdef";
    private const string ResponseSecret = "ps_response_secret_marker";
    private const string CardNumber = "43301234****123*";

    private readonly CapturingLoggerProvider _logs = new();
    private FakeTossApi _toss = null!;
    private WebApplication _server = null!;
    private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        _toss = await FakeTossApi.StartAsync();
        var settings = PaymentServerTestHost.Keys();
        settings["TossPayments:BaseUrl"] = _toss.BaseAddress.ToString();
        var (app, address) = await PaymentServerTestHost.StartAsync(settings, builder => builder.Logging.AddProvider(_logs));
        _server = app;
        _http = new HttpClient { BaseAddress = address };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
        await _toss.DisposeAsync();
    }

    private static string TossPayment(string status, decimal balance, string? approvedAt = "\"2026-11-23T12:18:14+09:00\"") => $$"""
        {"mId":"tvivarepublica","lastTransactionKey":"txrd_marker","paymentKey":"{{PaymentKey}}","orderId":"{{OrderId}}","orderName":"1번 테이블 주문",
         "status":"{{status}}","requestedAt":"2026-11-23T12:17:50+09:00","approvedAt":{{approvedAt}},"totalAmount":8000,"balanceAmount":{{balance}},
         "method":"카드","secret":"{{ResponseSecret}}","card":{"issuerCode":"61","number":"{{CardNumber}}","approveNo":"00000000"},
         "cancels":null,"failure":null,"version":"2024-06-01"}
        """;

    private async Task<(HttpStatusCode Status, string Body)> PostAsync(string path, object body)
    {
        using var response = await _http.PostAsJsonAsync(path, body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static void AssertNoSecrets(string text)
    {
        Assert.DoesNotContain(PaymentServerTestHost.SecretKey, text);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(PaymentServerTestHost.SecretKey + ":")), text);
        Assert.DoesNotContain(ResponseSecret, text);
        Assert.DoesNotContain(CardNumber, text);
    }

    [Fact]
    public async Task 승인은_토스_형식으로_보내고_앱이_쓰는_필드만_돌려준다()
    {
        _toss.Body = TossPayment("DONE", 8000);

        var (status, body) = await PostAsync("/api/payments/confirm", new { paymentKey = PaymentKey, orderId = OrderId, amount = 8000 });

        Assert.Equal(HttpStatusCode.OK, status);
        var request = Assert.Single(_toss.Requests);
        Assert.Equal(("POST", "/v1/payments/confirm"), (request.Method, request.Path));
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(PaymentServerTestHost.SecretKey + ":")), request.Authorization);
        Assert.Equal("2024-06-01", request.TossVersion);
        Assert.Equal(OrderId, request.IdempotencyKey);
        using (var sent = JsonDocument.Parse(request.Body))
        {
            Assert.Equal(PaymentKey, sent.RootElement.GetProperty("paymentKey").GetString());
            Assert.Equal(OrderId, sent.RootElement.GetProperty("orderId").GetString());
            Assert.Equal(8000, sent.RootElement.GetProperty("amount").GetInt64());
        }

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(PaymentKey, root.GetProperty("paymentKey").GetString());
        Assert.Equal(OrderId, root.GetProperty("orderId").GetString());
        Assert.Equal("DONE", root.GetProperty("status").GetString());
        Assert.Equal(8000m, root.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(8000m, root.GetProperty("balanceAmount").GetDecimal());
        Assert.Equal("txrd_marker", root.GetProperty("lastTransactionKey").GetString());
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 12, 18, 14, TimeSpan.FromHours(9)), root.GetProperty("approvedAt").GetDateTimeOffset());
        Assert.Equal(["paymentKey", "orderId", "status", "totalAmount", "balanceAmount", "lastTransactionKey", "approvedAt"],
            root.EnumerateObject().Select(p => p.Name));
        AssertNoSecrets(body);
    }

    [Fact]
    public async Task 조회는_결제_키로_토스_결제를_읽는다()
    {
        _toss.Body = TossPayment("IN_PROGRESS", 8000, approvedAt: "null");

        var (status, body) = await PostAsync("/api/payments/query", new { paymentKey = PaymentKey });

        Assert.Equal(HttpStatusCode.OK, status);
        var request = Assert.Single(_toss.Requests);
        Assert.Equal(("GET", $"/v1/payments/{PaymentKey}"), (request.Method, request.Path));
        using var json = JsonDocument.Parse(body);
        Assert.Equal("IN_PROGRESS", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("approvedAt").ValueKind);
        AssertNoSecrets(body);
    }

    [Theory]
    [InlineData(8000)]
    [InlineData(null)]
    public async Task 취소는_사유와_금액을_보내고_취소_상태를_돌려준다(int? amount)
    {
        _toss.Body = TossPayment("CANCELED", 0);

        var (status, body) = await PostAsync("/api/payments/cancel", new { paymentKey = PaymentKey, cancelReason = "손님 요청", cancelAmount = amount });

        Assert.Equal(HttpStatusCode.OK, status);
        var request = Assert.Single(_toss.Requests);
        Assert.Equal(("POST", $"/v1/payments/{PaymentKey}/cancel"), (request.Method, request.Path));
        using (var sent = JsonDocument.Parse(request.Body))
        {
            Assert.Equal("손님 요청", sent.RootElement.GetProperty("cancelReason").GetString());
            // 금액이 없으면 필드를 빼서 전액 취소로 보낸다.
            Assert.Equal(amount, sent.RootElement.TryGetProperty("cancelAmount", out var sentAmount) ? sentAmount.GetInt32() : null);
        }
        using var json = JsonDocument.Parse(body);
        Assert.Equal("CANCELED", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(0m, json.RootElement.GetProperty("balanceAmount").GetDecimal());
    }

    [Theory]
    [InlineData(403, "{\"code\":\"REJECT_CARD_COMPANY\",\"message\":\"카드사에서 결제를 거절했습니다.\"}", "REJECT_CARD_COMPANY", "카드사에서 결제를 거절했습니다.")]
    [InlineData(404, "{\"code\":\"NOT_FOUND_PAYMENT\",\"message\":\"존재하지 않는 결제 정보 입니다.\"}", "NOT_FOUND_PAYMENT", "존재하지 않는 결제 정보 입니다.")]
    [InlineData(500, "upstream error", "UNKNOWN_ERROR", "알 수 없는 오류가 발생했습니다.")]
    public async Task 토스_오류는_상태와_코드와_메시지를_그대로_전달한다(int tossStatus, string tossBody, string code, string message)
    {
        _toss.StatusCode = tossStatus;
        _toss.Body = tossBody;

        var (status, body) = await PostAsync("/api/payments/confirm", new { paymentKey = PaymentKey, orderId = OrderId, amount = 8000 });

        Assert.Equal(tossStatus, (int)status);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task 토스가_성공이라며_해석할_수_없는_본문을_주면_502로_알린다()
    {
        _toss.Body = "not json";

        var (status, body) = await PostAsync("/api/payments/query", new { paymentKey = PaymentKey });

        Assert.Equal(HttpStatusCode.BadGateway, status);
        Assert.Contains("TOSS_BAD_RESPONSE", body);
    }

    [Fact]
    public async Task 토스에_연결하지_못하면_502로_알린다()
    {
        var closed = _toss.BaseAddress;
        await _toss.DisposeAsync();
        _toss = await FakeTossApi.StartAsync();
        var settings = PaymentServerTestHost.Keys();
        settings["TossPayments:BaseUrl"] = closed.ToString();
        var (app, address) = await PaymentServerTestHost.StartAsync(settings);
        await using var _ = app;
        using var http = new HttpClient { BaseAddress = address };

        using var response = await http.PostAsJsonAsync("/api/payments/query", new { paymentKey = PaymentKey });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("TOSS_UNREACHABLE", await response.Content.ReadAsStringAsync());
    }

    public static TheoryData<string, string> InvalidRequests => new()
    {
        { "/api/payments/confirm", "{\"orderId\":\"T20261123-0001\",\"amount\":8000}" },
        { "/api/payments/confirm", "{\"paymentKey\":\"k\",\"orderId\":\"short\",\"amount\":8000}" },
        { "/api/payments/confirm", "{\"paymentKey\":\"k\",\"orderId\":\"T20261123/0001\",\"amount\":8000}" },
        { "/api/payments/confirm", "{\"paymentKey\":\"k\",\"orderId\":\"T20261123-0001\",\"amount\":0}" },
        { "/api/payments/query", "{\"paymentKey\":\" \"}" },
        { "/api/payments/cancel", "{\"paymentKey\":\"k\",\"cancelReason\":\"\"}" },
        { "/api/payments/cancel", "{\"paymentKey\":\"k\",\"cancelReason\":\"요청\",\"cancelAmount\":-1}" }
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task 형식이_틀린_요청은_토스에_보내지_않고_400으로_돌려준다(string path, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(path, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("INVALID_REQUEST", await response.Content.ReadAsStringAsync());
        Assert.Empty(_toss.Requests);
    }

    [Fact]
    public async Task JSON이_아닌_요청은_받지_않는다()
    {
        // 다른 사이트의 단순 폼 전송(text/plain)으로는 취소를 부를 수 없다.
        using var content = new StringContent("{\"paymentKey\":\"k\",\"cancelReason\":\"요청\"}", Encoding.UTF8, "text/plain");
        using var response = await _http.PostAsync("/api/payments/cancel", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Empty(_toss.Requests);
    }

    [Fact]
    public async Task 승인_조회_취소와_오류의_로그에_시크릿_키와_결제_키와_응답_비밀값이_없다()
    {
        _toss.Body = TossPayment("DONE", 8000);
        await PostAsync("/api/payments/confirm", new { paymentKey = PaymentKey, orderId = OrderId, amount = 8000 });
        await PostAsync("/api/payments/query", new { paymentKey = PaymentKey });
        _toss.Body = TossPayment("CANCELED", 0);
        await PostAsync("/api/payments/cancel", new { paymentKey = PaymentKey, cancelReason = "손님 요청" });
        _toss.StatusCode = 401;
        _toss.Body = "{\"code\":\"UNAUTHORIZED_KEY\",\"message\":\"인증되지 않은 시크릿 키 혹은 클라이언트 키 입니다.\"}";
        await PostAsync("/api/payments/confirm", new { paymentKey = PaymentKey, orderId = OrderId, amount = 8000 });

        var log = string.Join("\n", _logs.Messages);
        Assert.Contains(OrderId, log);
        Assert.Contains("UNAUTHORIZED_KEY", log);
        AssertNoSecrets(log);
        Assert.DoesNotContain(PaymentKey, log);
    }
}
