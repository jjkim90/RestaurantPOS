using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using RestaurantPOS.Core.DTOs.TossPayments;
using RestaurantPOS.Core.Interfaces;
using Serilog;

namespace RestaurantPOS.WPF.Infrastructure.Payments
{
    /// <summary>승인 서버가 돌려준 오류. 토스 오류는 코드와 메시지를 그대로 담는다.</summary>
    public sealed class PaymentServerException(string code, string message, Exception? innerException = null)
        : InvalidOperationException(message, innerException)
    {
        public const string Unreachable = "PAYMENT_SERVER_UNREACHABLE";

        public const string Timeout = "PAYMENT_SERVER_TIMEOUT";

        public const string BadResponse = "PAYMENT_SERVER_BAD_RESPONSE";

        public string Code { get; } = code;
    }

    /// <summary>
    /// 토스 모드의 결제 API. 승인·조회·취소를 로컬 승인 서버(<c>/api/payments/*</c>)에 맡기고, 앱은 토스 키를 갖지 않는다.
    /// 부르기 전에 서버가 응답하는지 확인하고, 꺼져 있으면 다시 띄운다. 결제 키는 본문으로만 보내고 로그에 남기지 않는다.
    /// </summary>
    public sealed class PaymentServerClient : ITossPaymentsService, IDisposable
    {
        // 승인 서버가 토스를 기다리는 시간(60초)보다 길게 둔다.
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(75);

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly PaymentServerProcess _server;
        private readonly ILogger _logger;
        private readonly HttpClient _http;

        public PaymentServerClient(PaymentServerProcess server, ILogger logger)
        {
            _server = server;
            _logger = logger;
            _http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(2) })
            {
                BaseAddress = server.BaseAddress,
                Timeout = RequestTimeout
            };
        }

        public bool IsAvailable => true;

        public Task<PaymentResponseDto> ConfirmPaymentAsync(string paymentKey, string orderId, decimal amount) =>
            SendAsync("결제 승인", "api/payments/confirm", new { paymentKey, orderId, amount = ToWon(amount) });

        public Task<PaymentResponseDto> GetPaymentAsync(string paymentKey) =>
            SendAsync("결제 정보 조회", "api/payments/query", new { paymentKey });

        public Task<PaymentResponseDto> CancelPaymentAsync(string paymentKey, string cancelReason, decimal? cancelAmount = null) =>
            SendAsync("결제 취소", "api/payments/cancel", new { paymentKey, cancelReason, cancelAmount = cancelAmount is { } value ? ToWon(value) : (long?)null });

        // 결제 페이지 주소(PaymentRedirect.PageUrl)와 같은 방식으로 원 단위로 맞춘다.
        private static long ToWon(decimal amount) => (long)Math.Round(amount);

        private async Task<PaymentResponseDto> SendAsync(string operation, string path, object body)
        {
            var status = await _server.EnsureReadyAsync();
            if (!status.IsReady)
                throw new PaymentServerException(PaymentServerException.Unreachable, $"{operation} 실패: 로컬 승인 서버에 연결할 수 없습니다. {status.FailureReason}");

            HttpResponseMessage response;
            try
            {
                response = await _http.PostAsJsonAsync(path, body, Json);
            }
            catch (TaskCanceledException ex)
            {
                _logger.Warning("승인 서버 {Operation} 응답 시간 초과", operation);
                throw new PaymentServerException(PaymentServerException.Timeout, $"{operation} 실패: 승인 서버가 제시간에 응답하지 않았습니다.", ex);
            }
            catch (HttpRequestException ex)
            {
                _logger.Warning("승인 서버 {Operation} 연결 실패 {Error}", operation, ex.HttpRequestError);
                throw new PaymentServerException(PaymentServerException.Unreachable, $"{operation} 실패: 로컬 승인 서버에 연결할 수 없습니다.", ex);
            }

            using (response)
            {
                var text = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode)
                {
                    var payment = Read<PaymentSummary>(text)
                        ?? throw new PaymentServerException(PaymentServerException.BadResponse, $"{operation} 실패: 승인 서버 응답을 해석하지 못했습니다.");
                    _logger.Information("승인 서버 {Operation} {OrderId} {Status}", operation, payment.OrderId, payment.Status);
                    return new PaymentResponseDto
                    {
                        PaymentKey = payment.PaymentKey,
                        OrderId = payment.OrderId,
                        Status = payment.Status,
                        TotalAmount = payment.TotalAmount,
                        BalanceAmount = payment.BalanceAmount,
                        LastTransactionKey = payment.LastTransactionKey,
                        ApprovedAt = payment.ApprovedAt?.LocalDateTime
                    };
                }

                var error = Read<PaymentError>(text);
                var code = string.IsNullOrWhiteSpace(error?.Code) ? $"HTTP_{(int)response.StatusCode}" : error.Code;
                _logger.Warning("승인 서버 {Operation} 실패 {HttpStatus} {Code}", operation, (int)response.StatusCode, code);
                throw new PaymentServerException(code, $"{operation} 실패: {(string.IsNullOrWhiteSpace(error?.Message) ? "승인 서버가 오류를 돌려줬습니다." : error.Message)}");
            }
        }

        private static T? Read<T>(string text) where T : class
        {
            try
            {
                return JsonSerializer.Deserialize<T>(text, Json);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public void Dispose() => _http.Dispose();

        // 승인 서버 응답 형식(RestaurantPOS.PaymentServer의 PaymentSummary·PaymentError와 같다).
        private sealed record PaymentSummary(
            string? PaymentKey, string? OrderId, string? Status, decimal TotalAmount, decimal BalanceAmount,
            string? LastTransactionKey, DateTimeOffset? ApprovedAt);

        private sealed record PaymentError(string? Code, string? Message);
    }
}
