using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RestaurantPOS.PaymentServer;

/// <summary>토스 API 호출 결과. 성공이면 <see cref="Payment"/>, 실패면 HTTP 상태와 <see cref="Error"/>.</summary>
internal sealed record TossApiResult(PaymentSummary? Payment, int StatusCode, PaymentError? Error)
{
    public static TossApiResult Ok(PaymentSummary payment) => new(payment, StatusCodes.Status200OK, null);

    public static TossApiResult Fail(int statusCode, string code, string message) => new(null, statusCode, new PaymentError(code, message));

    public IResult ToHttpResult() => Payment != null ? Results.Json(Payment) : Results.Json(Error, statusCode: StatusCode);
}

/// <summary>
/// 토스페이먼츠 결제 승인·조회·취소 API. 시크릿 키는 이 프로세스 안에서 Basic 인증 헤더로만 쓴다.
/// 로그에는 주문번호와 상태만 남기고 결제 키, 인증 헤더, 응답 본문은 남기지 않는다.
/// </summary>
internal sealed class TossApiClient : IDisposable
{
    /// <summary>응답 필드 해석을 확인한 API 버전. 개발자센터 설정과 같다.</summary>
    public const string ApiVersion = "2024-06-01";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly ILogger<TossApiClient> _logger;

    public TossApiClient(PaymentServerSettings settings, ILogger<TossApiClient> logger)
    {
        _logger = logger;
        // 승인 API는 응답이 늦을 수 있어 토스 권장(최대 60초)만큼 기다린다.
        _http = new HttpClient { BaseAddress = settings.TossApiBaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(settings.SecretKey + ":")));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.Add("Toss-Version", ApiVersion);
    }

    public Task<TossApiResult> ConfirmAsync(string paymentKey, string orderId, long amount, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "v1/payments/confirm")
        {
            Content = JsonContent.Create(new { paymentKey, orderId, amount }, options: Json)
        };
        // 같은 주문번호의 승인을 다시 보내도 한 번만 승인되게 한다.
        request.Headers.Add("Idempotency-Key", orderId);
        return SendAsync("승인", request, cancellationToken);
    }

    public Task<TossApiResult> GetAsync(string paymentKey, CancellationToken cancellationToken) =>
        SendAsync("조회", new HttpRequestMessage(HttpMethod.Get, $"v1/payments/{Uri.EscapeDataString(paymentKey)}"), cancellationToken);

    public Task<TossApiResult> CancelAsync(string paymentKey, string cancelReason, long? cancelAmount, CancellationToken cancellationToken) =>
        SendAsync("취소", new HttpRequestMessage(HttpMethod.Post, $"v1/payments/{Uri.EscapeDataString(paymentKey)}/cancel")
        {
            Content = JsonContent.Create(new { cancelReason, cancelAmount }, options: Json)
        }, cancellationToken);

    private async Task<TossApiResult> SendAsync(string operation, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("토스 {Operation} 요청을 보내지 못했습니다: {Error}", operation, ex.GetType().Name);
                return TossApiResult.Fail(StatusCodes.Status502BadGateway, "TOSS_UNREACHABLE", "토스페이먼츠 API에 연결하지 못했습니다.");
            }

            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    var payment = TryParse<PaymentSummary>(body);
                    if (payment == null)
                    {
                        _logger.LogWarning("토스 {Operation} 응답을 해석하지 못했습니다", operation);
                        return TossApiResult.Fail(StatusCodes.Status502BadGateway, "TOSS_BAD_RESPONSE", "토스페이먼츠 응답을 해석하지 못했습니다.");
                    }

                    _logger.LogInformation("토스 {Operation} {OrderId} {Status}", operation, payment.OrderId, payment.Status);
                    return TossApiResult.Ok(payment);
                }

                var error = TryParse<TossError>(body);
                var code = string.IsNullOrWhiteSpace(error?.Code) ? "UNKNOWN_ERROR" : error.Code;
                var message = string.IsNullOrWhiteSpace(error?.Message) ? "알 수 없는 오류가 발생했습니다." : error.Message;
                _logger.LogWarning("토스 {Operation} 실패 {StatusCode} {Code}", operation, (int)response.StatusCode, code);
                return TossApiResult.Fail((int)response.StatusCode, code, message);
            }
        }
    }

    private static T? TryParse<T>(string body) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(body, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();

    private sealed record TossError(string? Code, string? Message);
}
