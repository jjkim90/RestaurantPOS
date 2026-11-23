using RestaurantPOS.WPF.Infrastructure.Payments;

namespace RestaurantPOS.Tests.Payments;

/// <summary>결제창 결과 주소 해석: 승인 서버 origin의 정확한 성공·실패 경로만 결과로 읽는다(A4).</summary>
public sealed class PaymentRedirectTests
{
    private static readonly Uri Server = new("http://localhost:5117/");

    [Fact]
    public void 성공_주소에서_결제_키와_주문번호와_금액을_읽는다()
    {
        var redirect = PaymentRedirect.Parse(Server, "http://localhost:5117/payment/success?paymentType=NORMAL&orderId=T-0001-abcdef&paymentKey=tgen_key&amount=8000");

        Assert.Equal(new PaymentRedirect(PaymentRedirectKind.Success, "tgen_key", "T-0001-abcdef", 8000m), redirect);
    }

    [Fact]
    public void 실패_주소에서_코드와_메시지를_읽는다()
    {
        var redirect = PaymentRedirect.Parse(Server, "http://localhost:5117/payment/fail?code=REJECT_CARD_COMPANY&message=" + Uri.EscapeDataString("카드사 거절"));

        Assert.Equal(new PaymentRedirect(PaymentRedirectKind.Failure, ErrorCode: "REJECT_CARD_COMPANY", ErrorMessage: "카드사 거절"), redirect);
    }

    [Theory]
    [InlineData("USER_CANCEL")]
    [InlineData("PAY_PROCESS_CANCELED")]
    public void 사용자가_닫은_실패는_취소로_읽는다(string code)
    {
        var redirect = PaymentRedirect.Parse(Server, $"http://localhost:5117/payment/fail?code={code}&message=x");

        Assert.Equal(PaymentRedirectKind.Cancelled, redirect!.Kind);
    }

    [Theory]
    [InlineData("https://evil.example/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://localhost:5118/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("https://localhost:5117/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://127.0.0.1:5117/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://localhost:5117/payment/success/extra?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://localhost:5117/x/payment/success?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://localhost:5117/payment/successful?paymentKey=k&orderId=o&amount=1")]
    [InlineData("http://localhost:5117/payment/failure?code=X")]
    [InlineData("https://pay.toss.im/payfront/success")]
    [InlineData("http://localhost:5117/payment?orderId=o&amount=1&orderName=a")]
    [InlineData("about:blank")]
    [InlineData("not a url")]
    public void 다른_origin이나_경로가_일부만_같은_주소는_결과로_읽지_않는다(string url)
    {
        Assert.Null(PaymentRedirect.Parse(Server, url));
    }

    [Theory]
    [InlineData("http://localhost:5117/payment/success?orderId=o&amount=1")]
    [InlineData("http://localhost:5117/payment/success?paymentKey=k&amount=1")]
    [InlineData("http://localhost:5117/payment/success?paymentKey=k&orderId=o&amount=abc")]
    [InlineData("http://localhost:5117/payment/success?paymentKey=k&orderId=o&amount=0")]
    public void 성공_주소에_값이_빠지면_실패로_읽어_창이_멈추지_않게_한다(string url)
    {
        var redirect = PaymentRedirect.Parse(Server, url);

        Assert.Equal(PaymentRedirectKind.Failure, redirect!.Kind);
        Assert.Equal("INVALID_REDIRECT", redirect.ErrorCode);
    }

    [Fact]
    public void 결제_페이지_주소는_주문_정보를_쿼리로_인코딩한다()
    {
        var url = PaymentRedirect.PageUrl(Server, "T-0001-abcdef", 8000.4m, "1번 테이블 주문");

        Assert.Equal("http://localhost:5117/payment?orderId=T-0001-abcdef&amount=8000&orderName=1%EB%B2%88%20%ED%85%8C%EC%9D%B4%EB%B8%94%20%EC%A3%BC%EB%AC%B8", url.AbsoluteUri);
        Assert.True(PaymentRedirect.IsSameOrigin(Server, url.AbsoluteUri));
    }
}
