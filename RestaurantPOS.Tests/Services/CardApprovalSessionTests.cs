using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Modules.OrderModule.Services;

namespace RestaurantPOS.Tests.Services;

public class CardApprovalSessionTests
{
    [Fact]
    public async Task 지연된_승인_중_창_닫기와_중복_콜백은_결과를_바꾸지_않는다()
    {
        var session = new CardApprovalSession();
        Assert.True(session.Begin());
        Assert.False(session.Begin());
        session.Dismiss(CardPaymentResult.Cancelled());
        Assert.False(session.Result.IsCompleted);
        session.Finish(CardPaymentResult.Success("key", "tx"));
        session.Dismiss(CardPaymentResult.Cancelled());
        Assert.True((await session.Result).IsSuccess);
    }
}
