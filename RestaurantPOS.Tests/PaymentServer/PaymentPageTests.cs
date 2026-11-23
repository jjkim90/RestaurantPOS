using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;

namespace RestaurantPOS.Tests.PaymentServer;

/// <summary>결제 페이지: 클라이언트 키와 주문 정보를 담고 시크릿 키는 담지 않는다. 결과 주소는 서버 origin을 쓴다(A3).</summary>
public sealed class PaymentPageTests : IAsyncLifetime
{
    private WebApplication _server = null!;
    private HttpClient _http = null!;

    public async Task InitializeAsync()
    {
        var (app, address) = await PaymentServerTestHost.StartAsync();
        _server = app;
        _http = new HttpClient { BaseAddress = address };
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
    }

    private static JsonElement RequestBlock(string html)
    {
        var match = Regex.Match(html, "<script id=\"payment-request\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(match.Success);
        return JsonDocument.Parse(match.Groups[1].Value).RootElement.Clone();
    }

    [Fact]
    public async Task 결제_페이지는_클라이언트_키와_금액과_주문_정보를_담고_시크릿_키는_담지_않는다()
    {
        using var response = await _http.GetAsync("/payment?orderId=T20261123-0001-abcdef&amount=8000&orderName=" + Uri.EscapeDataString("1번 테이블 주문"));
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var request = RequestBlock(html);
        Assert.Equal(PaymentServerTestHost.ClientKey, request.GetProperty("clientKey").GetString());
        Assert.Equal("T20261123-0001-abcdef", request.GetProperty("orderId").GetString());
        Assert.Equal(8000, request.GetProperty("amount").GetInt64());
        Assert.Equal("1번 테이블 주문", request.GetProperty("orderName").GetString());
        Assert.DoesNotContain(PaymentServerTestHost.SecretKey, html);
        Assert.DoesNotContain("test_sk_", html);
        Assert.Contains("https://js.tosspayments.com/v2/standard", html);
        Assert.Contains("method: \"CARD\"", html);
        Assert.Contains("window.location.origin + \"/payment/success\"", html);
        Assert.Contains("window.location.origin + \"/payment/fail\"", html);
        Assert.Contains("토스 테스트 결제 · 실제 출금 없음", html);
    }

    [Fact]
    public async Task 주문명에_넣은_태그는_스크립트_블록을_벗어나지_못한다()
    {
        const string name = "</script><script>alert(1)</script>";

        var html = await _http.GetStringAsync("/payment?orderId=T20261123-0001-abcdef&amount=8000&orderName=" + Uri.EscapeDataString(name));

        Assert.DoesNotContain("<script>alert(1)", html);
        Assert.Equal(name, RequestBlock(html).GetProperty("orderName").GetString());
    }

    [Theory]
    [InlineData("amount=8000&orderName=a")]
    [InlineData("orderId=short&amount=8000&orderName=a")]
    [InlineData("orderId=T20261123-0001&amount=0&orderName=a")]
    [InlineData("orderId=T20261123-0001&amount=8000")]
    public async Task 주문_정보가_틀리면_결제_페이지를_주지_않는다(string query)
    {
        using var response = await _http.GetAsync("/payment?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("/payment/fail?code=USER_CANCEL&message=x")]
    public async Task 결과_주소를_직접_열면_안내만_보여_준다(string path)
    {
        var html = await _http.GetStringAsync(path);

        Assert.Contains("POS", html);
        Assert.DoesNotContain("paymentKey", html);
    }
}
