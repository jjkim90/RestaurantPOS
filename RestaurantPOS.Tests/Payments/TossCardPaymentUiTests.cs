using System.IO;
using System.Net;
using System.Net.Sockets;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Modules.OrderModule.Services;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;
using Serilog;

namespace RestaurantPOS.Tests.Payments;

/// <summary>토스 모드 카드 결제: 승인 서버를 쓸 수 없으면 결제창을 열지 않고 이유와 다시 시도를 안내한다(데모 대체 없음).</summary>
public sealed class TossCardPaymentUiTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly PaymentServerProcess _server;
    private readonly PaymentServerClient _client;

    public TossCardPaymentUiTests()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var closed = new Uri($"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/");
        probe.Stop();
        var missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}", PaymentServerOptions.ExecutableName);
        _server = new PaymentServerProcess(new PaymentServerOptions { BaseAddress = closed, ExecutablePath = missing }, Log.Logger);
        _client = new PaymentServerClient(_server, Log.Logger);
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
        _database.Dispose();
    }

    private TossCardPaymentUi CreateUi() =>
        new(_client, new OrderService(new UnitOfWork(_database.CreateContext()), new RecordingPrintService()), _server);

    [Fact]
    public async Task 승인_서버를_띄울_수_없으면_결제창_없이_이유와_다시_시도를_안내한다()
    {
        var ui = CreateUi();

        var result = await ui.RequestAsync(new OrderDTO { OrderId = 1, OrderNumber = "20261123-001", TableName = "테이블1", TotalAmount = 8000m }, 8000m);

        Assert.False(result.IsSuccess);
        Assert.False(result.IsCancelled);
        Assert.StartsWith(TossCardPaymentUi.ServerUnreachable, result.ErrorMessage);
        Assert.Contains("실행 파일을 찾지 못했습니다", result.ErrorMessage);
        Assert.Contains("다시 시도", result.ErrorMessage);
        Assert.Null(result.PaymentKey);
        Assert.False(_server.LastStatus!.IsReady);
    }

    [Fact]
    public void 토스_모드는_데모와_따로_테스트_결제_표시를_붙인다()
    {
        var ui = CreateUi();
        var viewModel = new PaymentViewModel(ui);

        Assert.False(ui.IsDemo);
        Assert.Equal("토스 테스트 결제 · 실제 출금 없음", ui.TestNotice);
        Assert.False(viewModel.CardIsDemo);
        Assert.True(viewModel.HasCardTestNotice);
        Assert.Equal(ui.TestNotice, viewModel.CardTestNotice);
    }
}
