using System.Windows.Documents;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Services;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Printing;

namespace RestaurantPOS.Tests.Services
{
    /// <summary>미리보기 방식에서 어떤 문서가 창으로 뜨고 어떤 문서가 "보기" 알림으로 건네지는지, 문서에 무엇이 찍히는지.</summary>
    public sealed class PrintPreviewTests
    {
        private sealed class RecordingPreview : IPrintPreview
        {
            public List<(string Title, string Text)> Shown { get; } = new();

            public List<(string Title, string Text)> Offered { get; } = new();

            public void Show(string title, FlowDocument document) => Shown.Add((title, TextOf(document)));

            public void Offer(string title, FlowDocument document) => Offered.Add((title, TextOf(document)));

            private static string TextOf(FlowDocument document) => new TextRange(document.ContentStart, document.ContentEnd).Text;
        }

        private static OrderDTO Order() => new()
        {
            OrderNumber = "20260101-001",
            TableName = "테이블1",
            TotalAmount = 10000m,
            OrderDetails = new List<OrderDetailDTO>
            {
                new() { MenuItemName = "김치찌개", Quantity = 1, UnitPrice = 8000m, SubTotal = 8000m, Status = "Confirmed" },
                new() { MenuItemName = "콜라", Quantity = 1, UnitPrice = 2000m, SubTotal = 2000m, Status = "Confirmed" },
                new() { MenuItemName = "불고기", Quantity = 1, UnitPrice = 12000m, SubTotal = 12000m, Status = "Cancelled", Note = "고객 변심" }
            }
        };

        [Fact]
        public void 주방_주문서는_창으로_띄우지_않고_건네기만_하고_영수증은_창으로_띄운다() => StaThread.Run(() =>
        {
            var preview = new RecordingPreview();
            var service = new PrintService(preview: preview) { Mode = PrintMode.Preview };
            var order = Order();

            Assert.True(service.PrintKitchenOrderAsync(order, order.OrderDetails.Take(1)).Result);
            Assert.True(service.PrintKitchenCancelAsync(order, order.OrderDetails.Skip(2), "고객 변심").Result);
            Assert.True(service.PrintKitchenTableChangeAsync(order, order.OrderDetails.Take(2), "테이블1", "테이블2", merged: false).Result);
            Assert.Empty(preview.Shown);
            Assert.Equal(new[] { "주방 주문서 (추가)", "주방 주문서 (취소)", "주방 주문서 (테이블 이동)" }, preview.Offered.Select(o => o.Title));
            Assert.Contains("사유: 고객 변심", preview.Offered[1].Text);
            Assert.Contains("테이블1 → 테이블2", preview.Offered[2].Text);

            Assert.True(service.PrintReceiptAsync(order).Result);
            var receipt = Assert.Single(preview.Shown);
            Assert.Equal("영수증", receipt.Title);
            Assert.Equal(3, preview.Offered.Count);
        });

        [Fact]
        public void 영수증_문서에는_취소한_메뉴가_찍히지_않는다() => StaThread.Run(() =>
        {
            var preview = new RecordingPreview();
            var service = new PrintService(preview: preview) { Mode = PrintMode.Preview };

            service.PrintReceiptAsync(Order()).Wait();

            var text = Assert.Single(preview.Shown).Text;
            Assert.Contains("김치찌개", text);
            Assert.Contains("콜라", text);
            Assert.DoesNotContain("불고기", text);
            Assert.Contains("10,000", text);
        });

        [Fact]
        public void 영수증_머리에는_설정한_매장_이름과_전화번호가_찍히고_전화번호를_비우면_빠진다() => StaThread.Run(() =>
        {
            var preview = new RecordingPreview();
            var service = new PrintService(preview: preview) { Mode = PrintMode.Preview };

            service.PrintReceiptAsync(Order()).Wait();
            Assert.Contains("맛있는 식당", preview.Shown[0].Text);
            Assert.Contains("Tel: 02-1234-5678", preview.Shown[0].Text);

            service.StoreName = "한옥마루";
            service.StorePhone = "";
            service.PrintReceiptAsync(Order()).Wait();
            Assert.Contains("한옥마루", preview.Shown[1].Text);
            Assert.DoesNotContain("맛있는 식당", preview.Shown[1].Text);
            Assert.DoesNotContain("Tel:", preview.Shown[1].Text);
        });

        [Fact]
        public void 건네받은_주방_주문서는_보기를_눌러야_미리보기_창으로_열린다() => StaThread.Run(() =>
        {
            var dialogs = new FakeDialogService();
            var toasts = new FakeToastService();
            var host = new PrintPreviewHost(dialogs, toasts);

            host.Offer("주방 주문서 (추가)", new FlowDocument());

            Assert.Empty(dialogs.Shown);
            var offered = Assert.Single(toasts.Actions);
            Assert.Equal("주방 주문서 (추가) 미리보기", offered.Message);
            Assert.Equal("보기", offered.ActionText);

            offered.Action();
            Assert.Equal("주방 주문서 (추가)", Assert.IsType<PrintPreviewViewModel>(Assert.Single(dialogs.Shown)).Title);
        });

        [Fact]
        public void 동작_버튼을_누르면_알림이_사라지고_동작이_한_번_실행된다() => StaThread.Run(() =>
        {
            var toasts = new ToastService();
            var runs = 0;

            toasts.Show("주방 주문서 미리보기", ToastKind.Info, "보기", () => runs++);
            toasts.Show("그냥 알림");

            var withAction = toasts.Toasts[0];
            Assert.True(withAction.HasAction);
            Assert.False(toasts.Toasts[1].HasAction);

            withAction.ActionCommand!.Execute(null);
            Assert.Equal(1, runs);
            Assert.DoesNotContain(withAction, toasts.Toasts);
            Assert.Single(toasts.Toasts);
        });
    }
}
