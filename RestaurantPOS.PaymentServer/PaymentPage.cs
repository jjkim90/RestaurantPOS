using System.Text.Json;

namespace RestaurantPOS.PaymentServer;

/// <summary>
/// POS의 결제창(WebView2)이 여는 토스 v2 카드 결제창 페이지. successUrl·failUrl은 이 서버 origin을 쓴다.
/// 클라이언트 키는 서버가 넣고, 시크릿 키는 페이지에 넣지 않는다. 결과 리다이렉트는 POS가 가로채고,
/// 직접 연 브라우저라면 안내 문구만 보여 준다(승인은 POS가 결제 시도를 저장한 뒤 따로 요청한다).
/// </summary>
internal static class PaymentPage
{
    public const string PagePath = "/payment";
    public const string SuccessPath = "/payment/success";
    public const string FailPath = "/payment/fail";

    private const int MaxOrderNameLength = 100;
    private const long MaxAmount = 100_000_000;

    public static void MapPaymentPage(this WebApplication app)
    {
        app.MapGet(PagePath, (string? orderId, long? amount, string? orderName, PaymentServerSettings settings) =>
        {
            if (orderId == null || !PaymentApi.OrderIdPattern().IsMatch(orderId))
                return Results.BadRequest("주문번호가 올바르지 않습니다.");
            if (amount is not (> 0 and <= MaxAmount))
                return Results.BadRequest("결제 금액이 올바르지 않습니다.");
            if (string.IsNullOrWhiteSpace(orderName) || orderName.Length > MaxOrderNameLength)
                return Results.BadRequest("주문명이 올바르지 않습니다.");

            // JSON 기본 인코더가 <, >, &, 따옴표를 이스케이프하므로 script 블록을 벗어날 수 없다.
            var request = JsonSerializer.Serialize(new { clientKey = settings.ClientKey, orderId, amount, orderName });
            return Results.Content(Page.Replace("{{REQUEST}}", request), "text/html; charset=utf-8");
        });

        app.MapGet(SuccessPath, () => Results.Content(Notice("결제 요청이 끝났습니다. POS 화면으로 돌아가세요."), "text/html; charset=utf-8"));
        app.MapGet(FailPath, () => Results.Content(Notice("결제를 마치지 못했습니다. POS 화면에서 다시 시도하세요."), "text/html; charset=utf-8"));
    }

    private static string Notice(string message) =>
        $"<!DOCTYPE html><html lang=\"ko\"><head><meta charset=\"utf-8\"><title>RestaurantPOS 결제</title></head>" +
        $"<body style=\"font-family:sans-serif;display:grid;place-items:center;height:100vh;margin:0\"><p>{System.Net.WebUtility.HtmlEncode(message)}</p></body></html>";

    private const string Page = """
        <!DOCTYPE html>
        <html lang="ko">
        <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>토스 테스트 결제</title>
            <script src="https://js.tosspayments.com/v2/standard"></script>
            <style>
                body { margin: 0; height: 100vh; display: grid; place-items: center; font-family: "Pretendard", "Malgun Gothic", sans-serif; background: #f9fafb; color: #191f28; }
                .notice { text-align: center; padding: 24px; }
                .notice small { display: block; margin-top: 8px; color: #6b7684; }
            </style>
        </head>
        <body>
            <div class="notice"><p id="message">결제창을 여는 중입니다…</p><small>토스 테스트 결제 · 실제 출금 없음</small></div>
            <script id="payment-request" type="application/json">{{REQUEST}}</script>
            <script>
                const post = (message) => window.chrome?.webview?.postMessage(JSON.stringify(message));
                const cancelCodes = ["USER_CANCEL", "PAY_PROCESS_CANCELED"];
                (async () => {
                    const request = JSON.parse(document.getElementById("payment-request").textContent);
                    try {
                        if (typeof TossPayments === "undefined") {
                            throw { code: "SDK_NOT_LOADED", message: "토스페이먼츠 SDK를 불러오지 못했습니다. 인터넷 연결을 확인하세요." };
                        }
                        const payment = TossPayments(request.clientKey).payment({ customerKey: TossPayments.ANONYMOUS });
                        await payment.requestPayment({
                            method: "CARD",
                            amount: { currency: "KRW", value: request.amount },
                            orderId: request.orderId,
                            orderName: request.orderName,
                            successUrl: window.location.origin + "/payment/success",
                            failUrl: window.location.origin + "/payment/fail",
                            card: { flowMode: "DEFAULT" }
                        });
                    } catch (error) {
                        const code = error?.code ?? "UNKNOWN";
                        const message = error?.message ?? "결제창을 열지 못했습니다.";
                        document.getElementById("message").textContent = cancelCodes.includes(code) ? "결제를 취소했습니다." : message;
                        post(cancelCodes.includes(code) ? { action: "paymentCancelled", code } : { action: "paymentFailed", code, message });
                    }
                })();
            </script>
        </body>
        </html>
        """;
}
