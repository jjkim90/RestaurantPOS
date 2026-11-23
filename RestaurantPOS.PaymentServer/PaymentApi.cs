using System.Text.RegularExpressions;

namespace RestaurantPOS.PaymentServer;

/// <summary>
/// POS가 부르는 승인·조회·취소 API. 시크릿 키가 필요한 토스 호출을 이 서버가 대신한다.
/// 결제 키는 모두 요청 본문으로 받아 URL과 요청 로그에 남지 않게 한다.
/// </summary>
internal static partial class PaymentApi
{
    private const int MaxPaymentKeyLength = 200;

    private const int MaxCancelReasonLength = 200;

    // 토스 주문번호 규칙: 영문 대소문자, 숫자, -, _, = 로 6~64자.
    [GeneratedRegex("^[A-Za-z0-9_=-]{6,64}$")]
    internal static partial Regex OrderIdPattern();

    public static void MapPaymentApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/payments");

        api.MapPost("/confirm", async (ConfirmPaymentRequest request, TossApiClient toss, CancellationToken cancellationToken) =>
        {
            if (PaymentKeyError(request.PaymentKey) is { } keyError)
                return keyError;
            if (request.OrderId == null || !OrderIdPattern().IsMatch(request.OrderId))
                return Invalid("주문번호는 영문, 숫자, -, _, = 로 된 6~64자여야 합니다.");
            if (request.Amount <= 0)
                return Invalid("결제 금액은 0보다 커야 합니다.");
            return (await toss.ConfirmAsync(request.PaymentKey!, request.OrderId, request.Amount, cancellationToken)).ToHttpResult();
        });

        api.MapPost("/query", async (QueryPaymentRequest request, TossApiClient toss, CancellationToken cancellationToken) =>
            PaymentKeyError(request.PaymentKey) ?? (await toss.GetAsync(request.PaymentKey!, cancellationToken)).ToHttpResult());

        api.MapPost("/cancel", async (CancelPaymentRequest request, TossApiClient toss, CancellationToken cancellationToken) =>
        {
            if (PaymentKeyError(request.PaymentKey) is { } keyError)
                return keyError;
            if (string.IsNullOrWhiteSpace(request.CancelReason) || request.CancelReason.Length > MaxCancelReasonLength)
                return Invalid($"취소 사유는 1~{MaxCancelReasonLength}자로 적어야 합니다.");
            if (request.CancelAmount is <= 0)
                return Invalid("취소 금액은 0보다 커야 합니다.");
            return (await toss.CancelAsync(request.PaymentKey!, request.CancelReason, request.CancelAmount, cancellationToken)).ToHttpResult();
        });
    }

    private static IResult? PaymentKeyError(string? paymentKey) =>
        string.IsNullOrWhiteSpace(paymentKey) || paymentKey.Length > MaxPaymentKeyLength ? Invalid("결제 키가 없거나 너무 깁니다.") : null;

    private static IResult Invalid(string message) =>
        Results.Json(new PaymentError("INVALID_REQUEST", message), statusCode: StatusCodes.Status400BadRequest);
}
