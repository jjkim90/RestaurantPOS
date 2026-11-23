using System.Text;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Extensions.Logging.Console;

namespace RestaurantPOS.PaymentServer;

/// <summary>
/// 로컬 승인 서버의 구성과 실행. POS는 종료 코드와 표준 오류의 <see cref="StartupErrorPrefix"/> 줄로 시작 실패 이유를 읽는다.
/// </summary>
internal static class PaymentServerHost
{
    public const string ServiceName = "RestaurantPOS.PaymentServer";

    public const string StartupErrorPrefix = "startup-error: ";

    public const int ExitStartFailed = 1;

    public const int ExitConfiguration = 2;

    public const int ExitPortUnavailable = 3;

    /// <summary>서버를 만든다. 설정이 잘못됐으면 <see cref="PaymentServerConfigurationException"/>을 던진다.</summary>
    /// <param name="loadUserSecrets">테스트는 이 PC의 실제 키를 읽지 않도록 끈다.</param>
    /// <param name="configure">설정 검사 전에 구성을 바꿀 기회(테스트용 설정, 로그 수집 등).</param>
    public static WebApplication Create(string[] args, bool loadUserSecrets = true, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        if (loadUserSecrets)
        {
            // 기본 구성은 Development 환경에서만 User Secrets를 읽는다. POS가 띄울 때도 같은 키를 쓰도록 환경과 관계없이 추가하고,
            // 환경 변수와 명령줄 인수가 계속 우선하도록 그 뒤에 다시 붙인다.
            builder.Configuration.AddUserSecrets(typeof(PaymentServerHost).Assembly, optional: true);
            builder.Configuration.AddEnvironmentVariables();
            builder.Configuration.AddCommandLine(args);
        }

        // POS가 표준 출력을 줄 단위로 로그에 옮긴다. 요청 경로·HTTP 클라이언트 로그는 결제 키가 섞일 수 있어 경고만 남긴다.
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options =>
        {
            options.SingleLine = true;
            options.ColorBehavior = LoggerColorBehavior.Disabled;
        });
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);

        configure?.Invoke(builder);

        var settings = PaymentServerSettings.Load(builder.Configuration);
        builder.WebHost.UseUrls(settings.Urls);
        builder.Services.AddSingleton(settings);
        // 다른 사이트가 DNS로 localhost를 가리켜 요청하는 경우를 막는다.
        builder.Services.Configure<HostFilteringOptions>(options => options.AllowedHosts = ["localhost", "127.0.0.1", "[::1]"]);
        builder.Services.AddSingleton<TossApiClient>();

        var app = builder.Build();
        if (settings.ConfiguredApiVersion is { Length: > 0 } version && version != TossApiClient.ApiVersion)
            app.Logger.LogWarning("설정의 토스 API 버전({Configured}) 대신 {Used}로 요청합니다.", version, TossApiClient.ApiVersion);

        app.MapGet("/health", () => Results.Json(new { service = ServiceName, status = "ok" }));
        app.MapPaymentApi();
        app.MapPaymentPage();
        return app;
    }

    public static async Task<int> RunAsync(string[] args)
    {
        UseUtf8WhenRedirected();

        WebApplication app;
        try
        {
            app = Create(args);
        }
        catch (PaymentServerConfigurationException ex)
        {
            return Fail(ExitConfiguration, ex.Message);
        }

        await using (app)
        {
            try
            {
                await app.StartAsync();
            }
            catch (IOException ex) when (ex.InnerException is AddressInUseException)
            {
                return Fail(ExitPortUnavailable, $"포트를 쓸 수 없습니다({string.Join(", ", app.Services.GetRequiredService<PaymentServerSettings>().Urls)}). 다른 프로그램이 같은 포트를 쓰는지 확인하세요.");
            }
            catch (Exception ex)
            {
                return Fail(ExitStartFailed, $"승인 서버를 시작하지 못했습니다: {ex.Message}");
            }

            await app.WaitForShutdownAsync();
            return 0;
        }
    }

    private static int Fail(int exitCode, string reason)
    {
        Console.Error.WriteLine(StartupErrorPrefix + reason);
        return exitCode;
    }

    // POS는 출력을 UTF-8로 읽는다. 터미널에서 직접 실행할 때는 콘솔 코드 페이지를 그대로 둔다.
    private static void UseUtf8WhenRedirected()
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (Console.IsOutputRedirected)
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
        if (Console.IsErrorRedirected)
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
    }
}
