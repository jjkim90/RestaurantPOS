using System.Collections.Concurrent;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace RestaurantPOS.Tests.PaymentServer;

/// <summary>이 PC 안에서만 응답하는 가짜 토스 API. 받은 요청을 기록하고 정해 둔 응답을 돌려준다.</summary>
internal sealed class FakeTossApi : IAsyncDisposable
{
    private readonly WebApplication _app;

    private FakeTossApi(WebApplication app, Uri baseAddress)
    {
        _app = app;
        BaseAddress = baseAddress;
    }

    public Uri BaseAddress { get; }

    public ConcurrentQueue<Recorded> Requests { get; } = new();

    public int StatusCode { get; set; } = 200;

    public string Body { get; set; } = "{}";

    public sealed record Recorded(string Method, string Path, string? Authorization, string? TossVersion, string? IdempotencyKey, string Body);

    public static async Task<FakeTossApi> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        FakeTossApi? fake = null;
        app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var request = context.Request;
            fake!.Requests.Enqueue(new Recorded(request.Method, request.Path, request.Headers.Authorization, request.Headers["Toss-Version"],
                request.Headers["Idempotency-Key"], await reader.ReadToEndAsync()));
            context.Response.StatusCode = fake.StatusCode;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(fake.Body);
        });
        await app.StartAsync();
        fake = new FakeTossApi(app, new Uri(app.Urls.Single()));
        return fake;
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}

/// <summary>로그 문장을 모은다(비밀값이 섞이는지 검사용).</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(this);

    public void Dispose()
    {
    }

    private sealed class Logger(CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.Messages.Enqueue(formatter(state, exception) + (exception == null ? string.Empty : " " + exception));
    }
}
