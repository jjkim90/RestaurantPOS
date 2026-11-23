using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace RestaurantPOS.WPF.Infrastructure.Payments
{
    /// <summary>승인 서버 실행 설정. 토스 모드 POS만 쓴다.</summary>
    public sealed class PaymentServerOptions
    {
        public const string DefaultUrl = "http://localhost:5117";

        public const string ExecutableName = "RestaurantPOS.PaymentServer.exe";

        /// <summary>승인 서버 주소(결제 페이지 origin과 같다).</summary>
        public Uri BaseAddress { get; init; } = new(DefaultUrl);

        /// <summary>서버 실행 파일. 없으면 시작할 때 이유를 알린다.</summary>
        public string? ExecutablePath { get; init; }

        /// <summary>시작 후 상태 확인이 응답할 때까지 기다리는 시간.</summary>
        public TimeSpan ReadyTimeout { get; init; } = TimeSpan.FromSeconds(20);

        /// <summary>서버 프로세스에 더할 환경 변수(테스트용).</summary>
        public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

        /// <summary>
        /// 설정 파일의 PaymentServer:Url, PaymentServer:Path를 읽는다. 경로가 없으면 소스에서 실행할 때의 위치
        /// (솔루션/RestaurantPOS.PaymentServer/bin/구성/대상 프레임워크)를 쓴다. 릴리스 zip에는 서버가 없다.
        /// </summary>
        public static PaymentServerOptions From(IConfiguration configuration, string baseDirectory)
        {
            var url = configuration["PaymentServer:Url"];
            if (!Uri.TryCreate(string.IsNullOrWhiteSpace(url) ? DefaultUrl : url.Trim(), UriKind.Absolute, out var address))
            {
                Log.Warning("PaymentServer:Url 값을 해석하지 못해 {Default}를 씁니다.", DefaultUrl);
                address = new Uri(DefaultUrl);
            }

            var path = configuration["PaymentServer:Path"];
            return new PaymentServerOptions
            {
                BaseAddress = address,
                ExecutablePath = string.IsNullOrWhiteSpace(path)
                    ? FindBesideSolution(baseDirectory)
                    : Path.GetFullPath(path.Trim(), baseDirectory)
            };
        }

        /// <summary>bin/구성/대상 프레임워크에서 실행 중이면 같은 솔루션의 서버 빌드 결과를 가리킨다.</summary>
        internal static string? FindBesideSolution(string baseDirectory)
        {
            var output = new DirectoryInfo(Path.TrimEndingDirectorySeparator(baseDirectory));
            var configuration = output.Parent;
            var bin = configuration?.Parent;
            var root = bin?.Parent?.Parent;
            if (root == null || !string.Equals(bin!.Name, "bin", StringComparison.OrdinalIgnoreCase))
                return null;
            return Path.Combine(root.FullName, "RestaurantPOS.PaymentServer", "bin", configuration!.Name, output.Name, ExecutableName);
        }
    }

    /// <summary>승인 서버를 쓸 수 있는지와, 쓸 수 없으면 그 이유.</summary>
    public sealed record PaymentServerStatus(bool IsReady, string? FailureReason)
    {
        public static readonly PaymentServerStatus Ready = new(true, null);

        public static PaymentServerStatus Failed(string reason) => new(false, reason);
    }

    /// <summary>
    /// 토스 모드 POS가 함께 띄우는 로컬 승인 서버. 화면 시작을 막지 않도록 백그라운드에서 띄우고,
    /// 상태 확인(/health)이 응답하면 쓸 수 있다고 본다. 같은 주소에 이미 응답하는 승인 서버가 있으면 새로 띄우지 않는다.
    /// 직접 띄운 서버는 Job Object에 넣어 POS가 어떻게 끝나든 남지 않게 한다. 서버 출력은 비밀값을 가려 POS 로그에 옮긴다.
    /// </summary>
    public sealed partial class PaymentServerProcess : IDisposable
    {
        private const string StartupErrorPrefix = "startup-error: ";

        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

        private readonly PaymentServerOptions _options;
        private readonly ILogger _logger;
        // Windows는 닫힌 포트의 연결 거부를 재시도하느라 약 2초 뒤에 알린다. 이 PC 안의 연결은 바로 되므로 짧게 끊는다.
        private readonly HttpClient _health = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromMilliseconds(500) })
        {
            Timeout = TimeSpan.FromSeconds(2)
        };
        private readonly SemaphoreSlim _gate = new(1, 1);
        private JobObject? _job;
        private Process? _process;
        private string? _startupError;
        private PaymentServerStatus? _status;
        private bool _disposed;

        public PaymentServerProcess(PaymentServerOptions options, ILogger logger)
        {
            _options = options;
            _logger = logger;
        }

        public Uri BaseAddress => _options.BaseAddress;

        /// <summary>이 POS가 띄워 아직 실행 중인 서버 프로세스 번호. 재사용했거나 꺼졌으면 null.</summary>
        public int? OwnedProcessId => _process is { HasExited: false } process ? process.Id : null;

        /// <summary>가장 최근 확인 결과. 아직 확인 전이면 null.</summary>
        public PaymentServerStatus? LastStatus => _status;

        /// <summary>화면 시작을 막지 않고 서버를 띄운다.</summary>
        public void Start() => _ = Task.Run(async () =>
        {
            try
            {
                await EnsureReadyAsync();
            }
            catch (Exception ex) when (!_disposed)
            {
                _logger.Error(ex, "승인 서버 시작 중 오류");
            }
            catch (Exception) when (_disposed)
            {
                // POS 종료로 시작을 끊었다.
            }
        });

        /// <summary>
        /// 서버를 쓸 수 있는지 확인한다. 준비 중이면 정해진 시간까지 기다린다. 직전에 실패했거나 아직 띄우지 않았으면 (다시) 띄운다.
        /// 쓰던 서버가 응답하지 않으면 이번에는 이유만 알리고, 다음 호출(다시 시도)에서 다시 띄운다.
        /// </summary>
        public async Task<PaymentServerStatus> EnsureReadyAsync(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_disposed)
                    return PaymentServerStatus.Failed("POS를 종료하는 중입니다.");

                if (_status is { IsReady: true })
                {
                    if (await IsHealthyAsync(cancellationToken))
                        return _status;
                    _status = PaymentServerStatus.Failed(DescribeLostServer());
                    _logger.Warning("승인 서버 응답 없음: {Reason}", _status.FailureReason);
                    StopOwnedProcess();
                    return _status;
                }

                _status = await StartAsync(cancellationToken);
                if (_status.IsReady)
                    _logger.Information("승인 서버 준비 완료 {Url}", BaseAddress);
                else
                    _logger.Warning("승인 서버를 쓸 수 없습니다: {Reason}", _status.FailureReason);
                return _status;
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<PaymentServerStatus> StartAsync(CancellationToken cancellationToken)
        {
            if (await IsHealthyAsync(cancellationToken))
            {
                _logger.Information("이미 실행 중인 승인 서버를 씁니다 {Url}", BaseAddress);
                return PaymentServerStatus.Ready;
            }

            var executable = _options.ExecutablePath;
            if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
                return PaymentServerStatus.Failed("승인 서버 실행 파일을 찾지 못했습니다. 토스 모드는 솔루션을 빌드한 뒤 소스에서 실행할 때만 쓸 수 있습니다.");

            StopOwnedProcess();
            _startupError = null;
            Process process;
            try
            {
                process = Launch(executable);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "승인 서버 실행 실패");
                return PaymentServerStatus.Failed($"승인 서버를 실행하지 못했습니다: {ex.Message}");
            }

            var waited = Stopwatch.StartNew();
            while (true)
            {
                if (process.HasExited)
                {
                    process.WaitForExit(); // 남은 출력(시작 실패 이유)을 마저 읽는다.
                    return PaymentServerStatus.Failed(_startupError ?? $"승인 서버가 시작하자마자 종료됐습니다(종료 코드 {process.ExitCode}).");
                }

                if (await IsHealthyAsync(cancellationToken))
                    return PaymentServerStatus.Ready;

                if (waited.Elapsed >= _options.ReadyTimeout)
                {
                    StopOwnedProcess();
                    return PaymentServerStatus.Failed($"승인 서버가 {_options.ReadyTimeout.TotalSeconds:0}초 안에 응답하지 않았습니다.");
                }

                await Task.Delay(PollInterval, cancellationToken);
            }
        }

        private Process Launch(string executable)
        {
            var info = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(executable)!
            };
            info.ArgumentList.Add("--urls");
            info.ArgumentList.Add(BaseAddress.GetLeftPart(UriPartial.Authority));
            foreach (var (name, value) in _options.Environment)
                info.Environment[name] = value;

            var process = new Process { StartInfo = info };
            process.OutputDataReceived += (_, e) => OnOutput(e.Data, isError: false);
            process.ErrorDataReceived += (_, e) => OnOutput(e.Data, isError: true);
            process.Start();
            try
            {
                _job ??= new JobObject();
                _job.Add(process);
            }
            catch
            {
                process.Kill(entireProcessTree: true);
                process.Dispose();
                throw;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _process = process;
            _logger.Information("승인 서버 실행 {Pid} {Url}", process.Id, BaseAddress);
            return process;
        }

        private void OnOutput(string? line, bool isError)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;

            var masked = MaskSecrets(line);
            if (masked.StartsWith(StartupErrorPrefix, StringComparison.Ordinal))
                _startupError = masked[StartupErrorPrefix.Length..].Trim();
            if (isError)
                _logger.Warning("[승인 서버] {Line}", masked);
            else
                _logger.Information("[승인 서버] {Line}", masked);
        }

        private string DescribeLostServer() =>
            _process is { HasExited: true } process
                ? $"승인 서버가 종료됐습니다(종료 코드 {process.ExitCode}). 다시 시도하면 새로 띄웁니다."
                : "승인 서버가 응답하지 않습니다. 다시 시도하면 새로 띄웁니다.";

        private async Task<bool> IsHealthyAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var response = await _health.GetAsync(new Uri(BaseAddress, "health"), cancellationToken);
                if (!response.IsSuccessStatusCode)
                    return false;
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                return json.RootElement.TryGetProperty("service", out var service) && service.GetString() == "RestaurantPOS.PaymentServer" &&
                       json.RootElement.TryGetProperty("status", out var status) && status.GetString() == "ok";
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        private void StopOwnedProcess()
        {
            var process = _process;
            _process = null;
            if (process == null)
                return;
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                _logger.Warning(ex, "승인 서버 종료 중 오류");
            }
            finally
            {
                process.Dispose();
            }
        }

        /// <summary>토스 키 형태의 문자열을 가린다. 서버는 키를 출력하지 않지만 POS 로그에 섞이지 않게 한 번 더 막는다.</summary>
        internal static string MaskSecrets(string line) => SecretPattern().Replace(line, "$1_***");

        [GeneratedRegex(@"\b((?:test|live)_(?:ck|sk|gck|gsk))_[A-Za-z0-9]+")]
        private static partial Regex SecretPattern();

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            StopOwnedProcess();
            _job?.Dispose();
            _health.Dispose();
        }
    }
}
