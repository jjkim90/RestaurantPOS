using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using RestaurantPOS.Services.Services;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace RestaurantPOS.Tests.Services;

public class PaymentLoggingTests
{
    [Fact]
    public async Task 승인_요청과_응답의_비밀값이_Debug_로그에_남지_않는다()
    {
        const string secret = "test-secret-marker";
        const string paymentKey = "test-payment-marker";
        const string responseSecret = "test-response-marker";
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TossPayments:BaseUrl"] = url, ["TossPayments:SecretKey"] = secret
        }).Build();
        var sink = new MemorySink();
        using var logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(sink).CreateLogger();
        var gateway = new TossPaymentsService(config, logger);
        var approval = gateway.ConfirmPaymentAsync(paymentKey, "order-1", 8000);
        using var client = await listener.AcceptTcpClientAsync(timeout.Token);
        using var stream = client.GetStream();
        using var reader = new System.IO.StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var bodyLength = 0;
        while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } line)
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                bodyLength = int.Parse(line["Content-Length:".Length..]);
        }
        var request = new char[bodyLength];
        await reader.ReadBlockAsync(request.AsMemory(), timeout.Token);
        Assert.Contains(paymentKey, new string(request));
        var body = $$"""{"status":"DONE","secret":"{{responseSecret}}"}""";
        var reply = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(reply), timeout.Token);
        Assert.Equal("DONE", (await approval.WaitAsync(timeout.Token)).Status);
        var log = string.Join("\n", sink.Messages);
        Assert.Contains("order-1", log);
        Assert.DoesNotContain(secret, log);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(secret + ":")), log);
        Assert.DoesNotContain(paymentKey, log);
        Assert.DoesNotContain(responseSecret, log);
    }

    private sealed class MemorySink : ILogEventSink
    {
        public List<string> Messages { get; } = new();
        public void Emit(LogEvent logEvent) => Messages.Add(logEvent.RenderMessage());
    }
}
