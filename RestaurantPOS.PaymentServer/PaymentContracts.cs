namespace RestaurantPOS.PaymentServer;

/// <summary>POS → 승인 서버 승인 요청. 결제창 성공 리다이렉트의 값을 그대로 넘긴다.</summary>
internal sealed record ConfirmPaymentRequest(string? PaymentKey, string? OrderId, long Amount);

/// <summary>POS → 승인 서버 조회 요청. 결제 키가 URL과 요청 로그에 남지 않도록 본문으로 받는다.</summary>
internal sealed record QueryPaymentRequest(string? PaymentKey);

/// <summary>POS → 승인 서버 취소 요청. 금액이 없으면 전액 취소다.</summary>
internal sealed record CancelPaymentRequest(string? PaymentKey, string? CancelReason, long? CancelAmount);

/// <summary>
/// 승인 서버 → POS 결제 응답. 토스 Payment 객체에서 앱이 쓰는 필드만 옮긴다(카드 정보, secret 등은 넘기지 않는다).
/// 필드 의미는 API 버전 2024-06-01 기준이다.
/// </summary>
internal sealed class PaymentSummary
{
    public string? PaymentKey { get; init; }

    public string? OrderId { get; init; }

    public string? Status { get; init; }

    public decimal TotalAmount { get; init; }

    public decimal BalanceAmount { get; init; }

    public string? LastTransactionKey { get; init; }

    public DateTimeOffset? ApprovedAt { get; init; }
}

/// <summary>오류 응답. 토스 오류는 코드와 메시지를 그대로 전달한다.</summary>
internal sealed record PaymentError(string Code, string Message);
