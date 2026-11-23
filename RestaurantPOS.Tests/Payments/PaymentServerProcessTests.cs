using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using RestaurantPOS.WPF.Infrastructure.Payments;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace RestaurantPOS.Tests.Payments;

/// <summary>POS가 띄우는 승인 서버의 수명: 준비 대기, 재사용, 시작 실패 이유, 다시 띄우기, 소유자 종료 시 정리(A7).</summary>
public sealed class PaymentServerProcessTests : IDisposable
{
    private readonly string _secretsRoot = Directory.CreateTempSubdirectory("pos-secrets-").FullName;
    private readonly MemorySink _sink = new();
    private readonly List<PaymentServerProcess> _owners = new();
    private readonly ILogger _logger;

    public PaymentServerProcessTests()
    {
        _logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(_sink).CreateLogger();
    }

    public void Dispose()
    {
        foreach (var owner in _owners)
            owner.Dispose();
        Directory.Delete(_secretsRoot, recursive: true);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string ServerExecutable =>
        PaymentServerOptions.FindBesideSolution(AppContext.BaseDirectory) ?? throw new InvalidOperationException("서버 실행 파일 위치를 찾지 못했습니다.");

    private PaymentServerOptions Options(int port, string clientKey = "test_ck_process", string secretKey = "test_sk_process", string? executable = null) => new()
    {
        BaseAddress = new Uri($"http://127.0.0.1:{port}"),
        ExecutablePath = executable ?? ServerExecutable,
        Environment = new Dictionary<string, string>
        {
            // 이 PC의 실제 User Secrets를 읽지 않게 빈 폴더로 돌린다.
            ["APPDATA"] = _secretsRoot,
            ["TossPayments__ClientKey"] = clientKey,
            ["TossPayments__SecretKey"] = secretKey
        }
    };

    private PaymentServerProcess Owner(PaymentServerOptions options)
    {
        var owner = new PaymentServerProcess(options, _logger);
        _owners.Add(owner);
        return owner;
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task<bool> RespondsAsync(int port)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            return (await http.GetAsync($"http://127.0.0.1:{port}/health")).IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    [Fact]
    public async Task 서버를_띄우고_상태_확인이_응답하면_준비됐다고_본다()
    {
        var port = FreePort();
        var owner = Owner(Options(port));

        var status = await owner.EnsureReadyAsync();

        Assert.True(status.IsReady, status.FailureReason);
        Assert.NotNull(owner.OwnedProcessId);
        Assert.True(await RespondsAsync(port));
        Assert.Contains(_sink.Messages, m => m.Contains("[승인 서버]") && m.Contains("Now listening on"));
    }

    [Fact]
    public async Task 같은_주소에_응답하는_서버가_있으면_새로_띄우지_않고_재사용한다()
    {
        var port = FreePort();
        var first = Owner(Options(port));
        Assert.True((await first.EnsureReadyAsync()).IsReady);

        var second = Owner(Options(port));
        var status = await second.EnsureReadyAsync();
        second.Dispose();

        Assert.True(status.IsReady);
        Assert.Null(second.OwnedProcessId);
        Assert.True(await RespondsAsync(port)); // 재사용한 쪽이 끝나도 남의 서버는 끄지 않는다.
    }

    [Fact]
    public async Task 서버가_시작을_거부하면_그_이유를_전달한다()
    {
        var owner = Owner(Options(FreePort(), "live_ck_process", "live_sk_process"));

        var status = await owner.EnsureReadyAsync();

        Assert.False(status.IsReady);
        Assert.Contains("라이브 키", status.FailureReason);
        Assert.Null(owner.OwnedProcessId);
        Assert.DoesNotContain(_sink.Messages, m => m.Contains("live_sk_process"));
    }

    [Fact]
    public async Task 다른_프로그램이_포트를_쓰고_있으면_그_이유를_전달한다()
    {
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var port = ((IPEndPoint)occupant.LocalEndpoint).Port;
        var owner = Owner(Options(port));

        var status = await owner.EnsureReadyAsync();

        Assert.False(status.IsReady);
        Assert.Contains("포트를 쓸 수 없습니다", status.FailureReason);
    }

    [Fact]
    public async Task 실행_파일이_없으면_그_이유를_전달한다()
    {
        var owner = Owner(Options(FreePort(), executable: Path.Combine(_secretsRoot, "missing.exe")));

        var status = await owner.EnsureReadyAsync();

        Assert.False(status.IsReady);
        Assert.Contains("실행 파일을 찾지 못했습니다", status.FailureReason);
    }

    [Fact]
    public async Task 쓰던_서버가_꺼지면_이유를_알리고_다시_시도할_때_다시_띄운다()
    {
        var owner = Owner(Options(FreePort()));
        Assert.True((await owner.EnsureReadyAsync()).IsReady);
        var firstId = owner.OwnedProcessId!.Value;
        using (var server = Process.GetProcessById(firstId))
        {
            server.Kill();
            await server.WaitForExitAsync();
        }

        var lost = await owner.EnsureReadyAsync();
        var retried = await owner.EnsureReadyAsync();

        Assert.False(lost.IsReady);
        Assert.Contains("종료됐습니다", lost.FailureReason);
        Assert.True(retried.IsReady, retried.FailureReason);
        Assert.NotEqual(firstId, owner.OwnedProcessId);
    }

    [Fact]
    public async Task 소유자가_정리하면_띄운_서버가_남지_않는다()
    {
        var port = FreePort();
        var owner = Owner(Options(port));
        Assert.True((await owner.EnsureReadyAsync()).IsReady);
        var processId = owner.OwnedProcessId!.Value;

        owner.Dispose();

        Assert.False(IsRunning(processId));
        Assert.False(await RespondsAsync(port));
        Assert.False((await owner.EnsureReadyAsync()).IsReady);
    }

    [Fact]
    public async Task Job_핸들이_닫히면_넣어_둔_프로세스를_OS가_종료한다()
    {
        // POS가 강제 종료되면 종료 처리 없이 핸들만 닫힌다. 그때도 서버가 남지 않는지 Job만으로 확인한다.
        var info = new ProcessStartInfo(ServerExecutable) { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("--urls");
        info.ArgumentList.Add($"http://127.0.0.1:{FreePort()}");
        foreach (var (name, value) in Options(0).Environment)
            info.Environment[name] = value;
        using var process = Process.Start(info)!;
        try
        {
            var job = new JobObject();
            job.Add(process);
            Assert.False(process.HasExited);

            job.Dispose();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await process.WaitForExitAsync(timeout.Token);
            Assert.True(process.HasExited);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
        }
    }

    [Theory]
    [InlineData("listening test_sk_AbC123xyz end", "listening test_sk_*** end")]
    [InlineData("key=live_ck_9zZ", "key=live_ck_***")]
    [InlineData("주문 T-0001 DONE", "주문 T-0001 DONE")]
    public void 서버_출력의_키_모양_문자열은_가려서_로그에_남긴다(string line, string expected)
    {
        Assert.Equal(expected, PaymentServerProcess.MaskSecrets(line));
    }

    [Fact]
    public void 소스_실행_위치에서는_솔루션의_서버_빌드_결과를_찾는다()
    {
        Assert.True(File.Exists(ServerExecutable), ServerExecutable);
        Assert.Null(PaymentServerOptions.FindBesideSolution(_secretsRoot)); // 릴리스처럼 bin 아래가 아니면 없다.
    }

    [Fact]
    public void 설정의_주소와_실행_파일_경로를_쓴다()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PaymentServer:Url"] = "http://localhost:6123",
            ["PaymentServer:Path"] = "server\\RestaurantPOS.PaymentServer.exe"
        }).Build();

        var options = PaymentServerOptions.From(configuration, _secretsRoot);

        Assert.Equal(new Uri("http://localhost:6123"), options.BaseAddress);
        Assert.Equal(Path.Combine(_secretsRoot, "server", "RestaurantPOS.PaymentServer.exe"), options.ExecutablePath);
        Assert.Equal(new Uri(PaymentServerOptions.DefaultUrl), PaymentServerOptions.From(new ConfigurationBuilder().Build(), _secretsRoot).BaseAddress);
    }

    private sealed class MemorySink : ILogEventSink
    {
        private readonly object _lock = new();
        private readonly List<string> _messages = new();

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_lock)
                    return _messages.ToList();
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (_lock)
                _messages.Add(logEvent.RenderMessage());
        }
    }
}
