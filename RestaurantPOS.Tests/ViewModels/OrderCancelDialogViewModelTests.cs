using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.OrderModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>취소 창: 수량 범위, 사유 필수, 취소 금액.</summary>
    public sealed class OrderCancelDialogViewModelTests
    {
        private static (OrderCancelDialogViewModel Dialog, List<object?> ClosedWith) Open(OrderCancelDialogViewModel dialog)
        {
            var closedWith = new List<object?>();
            dialog.CloseRequested += (_, e) => closedWith.Add(e.Result);
            return (dialog, closedWith);
        }

        [Fact]
        public void 사유를_골라야_취소할_수_있고_고른_수량과_사유로_닫힌다()
        {
            var (dialog, closedWith) = Open(OrderCancelDialogViewModel.ForItem("김치찌개", 3, 8000m));
            Assert.Equal("김치찌개 취소", dialog.Title);
            Assert.True(dialog.ShowQuantity);
            Assert.Equal(1, dialog.Quantity);
            Assert.Equal("8,000원", dialog.AmountText);
            Assert.False(dialog.ConfirmCommand.CanExecute());

            dialog.IncreaseCommand.Execute();
            dialog.SelectReasonCommand.Execute(dialog.Reasons.Single(r => r.Text == "품절"));
            dialog.SelectReasonCommand.Execute(dialog.Reasons.Single(r => r.Text == "고객 변심"));

            Assert.Equal("3개 중 2개", dialog.QuantityText);
            Assert.Equal("16,000원", dialog.AmountText);
            Assert.Single(dialog.Reasons, r => r.IsSelected);
            Assert.True(dialog.ConfirmCommand.CanExecute());

            dialog.ConfirmCommand.Execute();
            Assert.Equal(new OrderCancelChoice(2, "고객 변심"), Assert.Single(closedWith));
        }

        [Fact]
        public void 수량은_1부터_주문_수량까지만_움직이고_전부를_누르면_주문_수량이_된다()
        {
            var (dialog, _) = Open(OrderCancelDialogViewModel.ForItem("콜라", 2, 2000m));

            Assert.False(dialog.DecreaseCommand.CanExecute());
            dialog.IncreaseCommand.Execute();
            Assert.False(dialog.IncreaseCommand.CanExecute());
            dialog.Quantity = 99;
            Assert.Equal(2, dialog.Quantity);

            dialog.Quantity = 1;
            dialog.SelectAllCommand.Execute();
            Assert.Equal(2, dialog.Quantity);
        }

        [Fact]
        public void 한_개짜리_메뉴와_주문_전체_취소는_수량을_묻지_않는다()
        {
            var (single, _) = Open(OrderCancelDialogViewModel.ForItem("불고기", 1, 12000m));
            Assert.False(single.ShowQuantity);

            var (order, closedWith) = Open(OrderCancelDialogViewModel.ForOrder("테이블4", 36000m, "주문한 메뉴를 모두 취소하고 테이블을 비웁니다."));
            Assert.Equal("테이블4 주문 취소", order.Title);
            Assert.False(order.ShowQuantity);
            Assert.Equal("36,000원", order.AmountText);

            order.CancelCommand.Execute();
            Assert.Null(Assert.Single(closedWith));
        }
    }
}
