using RestaurantPOS.WPF.Infrastructure.Payments;

namespace RestaurantPOS.WPF.Modules.OrderModule.Services;

internal sealed class CardApprovalSession
{
    private readonly TaskCompletionSource<CardPaymentResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<CardPaymentResult> Result => _result.Task;
    public bool Approving { get; private set; }

    public bool Begin()
    {
        if (Approving || Result.IsCompleted) return false;
        Approving = true;
        return true;
    }

    public void Finish(CardPaymentResult result)
    {
        Approving = false;
        _result.TrySetResult(result);
    }

    public void Dismiss(CardPaymentResult result)
    {
        if (!Approving) _result.TrySetResult(result);
    }
}
