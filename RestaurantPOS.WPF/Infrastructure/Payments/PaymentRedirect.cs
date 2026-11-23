using System.Globalization;
using System.Web;

namespace RestaurantPOS.WPF.Infrastructure.Payments
{
    public enum PaymentRedirectKind
    {
        Success,
        Failure,
        Cancelled
    }

    /// <summary>토스 결제창이 successUrl·failUrl로 돌려보낸 결과.</summary>
    public sealed record PaymentRedirect(
        PaymentRedirectKind Kind,
        string? PaymentKey = null,
        string? OrderId = null,
        decimal Amount = 0,
        string? ErrorCode = null,
        string? ErrorMessage = null)
    {
        public const string PagePath = "/payment";
        public const string SuccessPath = "/payment/success";
        public const string FailPath = "/payment/fail";

        private static readonly string[] CancelCodes = ["USER_CANCEL", "PAY_PROCESS_CANCELED"];

        /// <summary>승인 서버의 결제 페이지 주소.</summary>
        public static Uri PageUrl(Uri serverOrigin, string orderId, decimal amount, string orderName) =>
            new(serverOrigin, $"{PagePath}?orderId={Uri.EscapeDataString(orderId)}" +
                              $"&amount={((long)Math.Round(amount)).ToString(CultureInfo.InvariantCulture)}" +
                              $"&orderName={Uri.EscapeDataString(orderName)}");

        /// <summary>스킴·호스트·포트가 승인 서버와 같은 주소인지.</summary>
        public static bool IsSameOrigin(Uri serverOrigin, string? url) => IsSameOrigin(serverOrigin, url, out _);

        private static bool IsSameOrigin(Uri serverOrigin, string? url, out Uri uri)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri!))
                return false;
            return Uri.Compare(uri, serverOrigin, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;
        }

        /// <summary>
        /// 이동하려는 주소가 승인 서버 origin(스킴·호스트·포트)과 성공·실패 경로에 정확히 맞을 때만 결과로 읽는다.
        /// 다른 origin이나 경로 일부만 같은 주소(카드사 화면 등)는 null로 두어 그대로 이동하게 한다.
        /// </summary>
        public static PaymentRedirect? Parse(Uri serverOrigin, string? url)
        {
            if (!IsSameOrigin(serverOrigin, url, out var uri))
                return null;

            var query = HttpUtility.ParseQueryString(uri.Query);
            if (string.Equals(uri.AbsolutePath, SuccessPath, StringComparison.Ordinal))
            {
                var paymentKey = query["paymentKey"];
                var orderId = query["orderId"];
                if (string.IsNullOrWhiteSpace(paymentKey) || string.IsNullOrWhiteSpace(orderId) ||
                    !decimal.TryParse(query["amount"], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                    return new PaymentRedirect(PaymentRedirectKind.Failure, ErrorCode: "INVALID_REDIRECT", ErrorMessage: "결제 결과를 읽지 못했습니다.");
                return new PaymentRedirect(PaymentRedirectKind.Success, paymentKey, orderId, amount);
            }

            if (string.Equals(uri.AbsolutePath, FailPath, StringComparison.Ordinal))
            {
                var code = query["code"];
                if (code != null && CancelCodes.Contains(code))
                    return new PaymentRedirect(PaymentRedirectKind.Cancelled, ErrorCode: code);
                return new PaymentRedirect(PaymentRedirectKind.Failure, ErrorCode: code ?? "UNKNOWN",
                    ErrorMessage: string.IsNullOrWhiteSpace(query["message"]) ? "카드 결제에 실패했습니다." : query["message"]);
            }

            return null;
        }
    }
}
