using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using RestaurantPOS.PaymentServer;

namespace RestaurantPOS.Tests.PaymentServer;

/// <summary>승인 서버 시작 조건: 테스트 키와 localhost 주소만 받고, 거부 이유를 키 값 없이 남긴다(A1).</summary>
public sealed class PaymentServerStartupTests
{
    private static PaymentServerSettings Load(IDictionary<string, string?> values) =>
        PaymentServerSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    [Theory]
    [InlineData(null, null, "키가 없습니다")]
    [InlineData("test_ck_only", " ", "키가 없습니다")]
    [InlineData("live_ck_value", "live_sk_value", "라이브 키")]
    [InlineData("test_ck_value", "live_sk_value", "라이브 키")]
    [InlineData("test_gck_value", "test_gsk_value", "개별 연동 테스트 키")]
    public void 테스트_키가_아니면_이유를_남기고_시작하지_않는다(string? clientKey, string? secretKey, string reason)
    {
        var error = Assert.Throws<PaymentServerConfigurationException>(() => Load(PaymentServerTestHost.Keys(clientKey, secretKey)));

        Assert.Contains(reason, error.Message);
        foreach (var key in new[] { clientKey, secretKey }.Where(k => !string.IsNullOrWhiteSpace(k)))
            Assert.DoesNotContain(key!, error.Message);
    }

    [Theory]
    [InlineData("http://0.0.0.0:5117")]
    [InlineData("http://*:5117")]
    [InlineData("http://+:5117")]
    [InlineData("http://192.168.0.10:5117")]
    [InlineData("http://localhost.example.com:5117")]
    [InlineData("https://localhost:5117")]
    [InlineData("http://localhost:5117;http://[::]:5118")]
    public void 이_PC_밖에서_접속할_수_있는_주소는_거부한다(string urls)
    {
        var settings = PaymentServerTestHost.Keys();
        settings["urls"] = urls;

        Assert.Throws<PaymentServerConfigurationException>(() => Load(settings));
    }

    [Theory]
    [InlineData(null, PaymentServerSettings.DefaultUrl)]
    [InlineData("http://127.0.0.1:6000", "http://127.0.0.1:6000")]
    [InlineData("http://[::1]:6000", "http://[::1]:6000")]
    public void localhost_주소로_연다(string? urls, string expected)
    {
        var settings = PaymentServerTestHost.Keys();
        settings["urls"] = urls;

        Assert.Equal(expected, Assert.Single(Load(settings).Urls));
    }

    [Fact]
    public void Kestrel_엔드포인트_설정은_주소_검사를_건너뛰므로_거부한다()
    {
        var settings = PaymentServerTestHost.Keys();
        settings["Kestrel:Endpoints:Any:Url"] = "http://0.0.0.0:5117";

        Assert.Throws<PaymentServerConfigurationException>(() => Load(settings));
    }

    [Fact]
    public async Task 키가_있으면_떠서_상태_확인에_응답한다()
    {
        var (app, address) = await PaymentServerTestHost.StartAsync();
        await using var _ = app;
        using var http = new HttpClient { BaseAddress = address };

        var health = await http.GetFromJsonAsync<Dictionary<string, string>>("/health");

        Assert.Equal(PaymentServerHost.ServiceName, health!["service"]);
        Assert.Equal("ok", health["status"]);
    }

    [Fact]
    public async Task 다른_호스트_이름으로_온_요청은_받지_않는다()
    {
        var (app, address) = await PaymentServerTestHost.StartAsync();
        await using var _ = app;
        using var http = new HttpClient { BaseAddress = address };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Host = "attacker.example";

        using var response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("no-keys")]
    [InlineData("live-keys")]
    [InlineData("public-address")]
    public async Task 실행_파일은_거부_이유를_표준_오류에_남기고_종료_코드_2로_끝난다(string refusal)
    {
        (string[] Args, Dictionary<string, string> Environment) start = refusal switch
        {
            "no-keys" => ([], new()),
            "live-keys" => ([], new() { ["TossPayments__ClientKey"] = "live_ck_env", ["TossPayments__SecretKey"] = "live_sk_env" }),
            _ => (["--urls", "http://0.0.0.0:0"], new() { ["TossPayments__ClientKey"] = "test_ck_env", ["TossPayments__SecretKey"] = "test_sk_env" })
        };
        var (args, environment) = start;
        var secretsRoot = Directory.CreateTempSubdirectory("pos-secrets-").FullName;
        try
        {
            var info = PaymentServerTestHost.IsolatedStartInfo(secretsRoot, args);
            foreach (var (name, value) in environment)
                info.Environment[name] = value;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = await process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await output;

            Assert.Equal(PaymentServerHost.ExitConfiguration, process.ExitCode);
            var reason = Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                line => line.StartsWith(PaymentServerHost.StartupErrorPrefix, StringComparison.Ordinal));
            Assert.Matches("[가-힣]", reason); // UTF-8로 읽어 한글이 깨지지 않는다
            foreach (var value in environment.Values)
                Assert.DoesNotContain(value, error + await output);
        }
        finally
        {
            Directory.Delete(secretsRoot, recursive: true);
        }
    }
}
