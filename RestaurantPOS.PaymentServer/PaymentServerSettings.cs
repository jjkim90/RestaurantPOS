namespace RestaurantPOS.PaymentServer;

/// <summary>시작할 수 없는 설정. 메시지는 POS 화면과 로그에 그대로 나가므로 키 값을 넣지 않는다.</summary>
internal sealed class PaymentServerConfigurationException(string message) : Exception(message);

/// <summary>
/// 승인 서버 설정. 토스 API 개별 연동 테스트 키(test_ck_, test_sk_)와 localhost 주소만 받는다.
/// 시크릿 키가 문자열로 찍히지 않도록 record가 아닌 class로 둔다.
/// </summary>
internal sealed class PaymentServerSettings
{
    public const string DefaultUrl = "http://localhost:5117";

    private PaymentServerSettings(string clientKey, string secretKey, string[] urls)
    {
        ClientKey = clientKey;
        SecretKey = secretKey;
        Urls = urls;
    }

    public string ClientKey { get; }

    public string SecretKey { get; }

    public string[] Urls { get; }

    public static PaymentServerSettings Load(IConfiguration configuration)
    {
        var clientKey = configuration["TossPayments:ClientKey"]?.Trim() ?? string.Empty;
        var secretKey = configuration["TossPayments:SecretKey"]?.Trim() ?? string.Empty;
        if (clientKey.Length == 0 || secretKey.Length == 0)
            throw new PaymentServerConfigurationException(
                "토스 테스트 키가 없습니다. User Secrets(restaurantpos-payment-server-5117ac05)의 TossPayments:ClientKey와 SecretKey를 확인하세요.");
        if (clientKey.StartsWith("live_", StringComparison.Ordinal) || secretKey.StartsWith("live_", StringComparison.Ordinal))
            throw new PaymentServerConfigurationException("라이브 키로는 실행하지 않습니다. 테스트 키(test_ck_, test_sk_)를 넣으세요.");
        if (!clientKey.StartsWith("test_ck_", StringComparison.Ordinal) || !secretKey.StartsWith("test_sk_", StringComparison.Ordinal))
            throw new PaymentServerConfigurationException(
                "토스 API 개별 연동 테스트 키가 아닙니다. ClientKey는 test_ck_, SecretKey는 test_sk_로 시작해야 합니다.");

        // 엔드포인트를 직접 정하는 Kestrel 설정은 아래 주소 검사를 건너뛰므로 받지 않는다.
        if (configuration.GetSection("Kestrel:Endpoints").Exists())
            throw new PaymentServerConfigurationException("Kestrel:Endpoints 설정은 쓸 수 없습니다. 주소는 --urls로 정하세요.");

        return new PaymentServerSettings(clientKey, secretKey, ParseUrls(configuration["urls"]));
    }

    private static string[] ParseUrls(string? value)
    {
        var urls = (value ?? DefaultUrl).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (urls.Length == 0)
            urls = [DefaultUrl];

        foreach (var url in urls)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp)
                throw new PaymentServerConfigurationException($"승인 서버 주소는 http://localhost:<포트> 형식이어야 합니다: {url}");
            // localhost, 127.0.0.0/8, [::1]만 통과한다. 0.0.0.0, *, + 같은 전체 바인딩과 다른 호스트 이름은 막는다.
            if (!uri.IsLoopback)
                throw new PaymentServerConfigurationException($"승인 서버는 이 PC 안(localhost)에서만 열 수 있습니다: {url}");
        }

        return urls;
    }
}
