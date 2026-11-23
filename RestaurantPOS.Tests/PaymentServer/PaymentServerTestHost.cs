using System.Diagnostics;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using RestaurantPOS.PaymentServer;

namespace RestaurantPOS.Tests.PaymentServer;

/// <summary>승인 서버를 테스트 프로세스 안이나 실제 실행 파일로 띄운다. 이 PC의 User Secrets(실제 키)는 읽지 않는다.</summary>
internal static class PaymentServerTestHost
{
    public const string ClientKey = "test_ck_unit_client";

    public const string SecretKey = "test_sk_unit_secret";

    public static Dictionary<string, string?> Keys(string? clientKey = ClientKey, string? secretKey = SecretKey) => new()
    {
        ["TossPayments:ClientKey"] = clientKey,
        ["TossPayments:SecretKey"] = secretKey
    };

    /// <summary>127.0.0.1의 빈 포트로 서버를 띄우고 실제 주소를 돌려준다.</summary>
    public static async Task<(WebApplication App, Uri BaseAddress)> StartAsync(
        IDictionary<string, string?>? settings = null, Action<WebApplicationBuilder>? configure = null)
    {
        var app = PaymentServerHost.Create(["--urls", "http://127.0.0.1:0"], loadUserSecrets: false, builder =>
        {
            builder.Configuration.AddInMemoryCollection(settings ?? Keys());
            configure?.Invoke(builder);
        });
        await app.StartAsync();
        return (app, new Uri(app.Urls.Single()));
    }

    /// <summary>
    /// 솔루션 빌드가 만든 서버 실행 파일. 테스트와 같은 구성(Debug/Release)과 대상 프레임워크 폴더에 있다.
    /// </summary>
    public static string ExecutablePath
    {
        get
        {
            var output = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
            var root = output.Parent!.Parent!.Parent!.Parent!.FullName;
            return Path.Combine(root, "RestaurantPOS.PaymentServer", "bin", output.Parent.Name, output.Name, "RestaurantPOS.PaymentServer.exe");
        }
    }

    /// <summary>User Secrets를 빈 폴더로 돌리고 토스 키 환경 변수를 지운 실행 정보.</summary>
    public static ProcessStartInfo IsolatedStartInfo(string secretsRoot, params string[] args)
    {
        var info = new ProcessStartInfo(ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath)!
        };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        info.Environment["APPDATA"] = secretsRoot;
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("TossPayments", StringComparison.OrdinalIgnoreCase)).ToList())
            info.Environment.Remove(name);
        return info;
    }
}
