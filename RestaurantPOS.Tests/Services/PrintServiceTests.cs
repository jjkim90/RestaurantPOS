using Microsoft.Extensions.Configuration;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Services;

namespace RestaurantPOS.Tests.Services
{
    /// <summary>출력 방식 설정 해석과 끄기 동작.</summary>
    public sealed class PrintServiceTests
    {
        [Theory]
        [InlineData("Printer", null, PrintMode.Printer)]
        [InlineData("off", null, PrintMode.Off)]
        [InlineData("Preview", "true", PrintMode.Preview)]
        [InlineData(null, "true", PrintMode.Off)]
        [InlineData(null, null, PrintMode.Preview)]
        [InlineData("Fax", null, PrintMode.Preview)]
        [InlineData("7", null, PrintMode.Preview)]
        public void Printing_Mode가_우선이고_없으면_이전_설정_그것도_없으면_미리보기(string? mode, string? disablePrinting, PrintMode expected)
        {
            var values = new Dictionary<string, string?>();
            if (mode != null)
            {
                values["Printing:Mode"] = mode;
            }

            if (disablePrinting != null)
            {
                values["PrinterSettings:DisablePrinting"] = disablePrinting;
            }

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

            Assert.Equal(expected, PrintService.ReadMode(configuration));
        }

        private static OrderDTO OrderWith(params (string Name, int Quantity, string Status)[] lines) => new()
        {
            OrderNumber = "20260101-001",
            OrderDetails = lines.Select(l => new OrderDetailDTO { MenuItemName = l.Name, Quantity = l.Quantity, Status = l.Status }).ToList()
        };

        [Fact]
        public void 영수증에는_취소한_메뉴를_찍지_않는다()
        {
            var order = OrderWith(("콜라", 1, "Confirmed"), ("김치찌개", 1, "Confirmed"), ("김치찌개", 1, "Cancelled"));

            var lines = PrintService.ReceiptLines(order);

            Assert.Equal(new[] { "김치찌개", "콜라" }, lines.Select(l => l.MenuItemName));
            Assert.DoesNotContain(lines, l => l.Status == "Cancelled");
        }

        [Fact]
        public void 추가_주문인지는_취소한_메뉴를_빼고_판단한다()
        {
            // 먼저 보낸 메뉴가 모두 취소됐다면, 지금 보내는 한 개가 사실상 첫 주문이다.
            var onlyCancelledBefore = OrderWith(("김치찌개", 1, "Cancelled"), ("콜라", 1, "Confirmed"));
            Assert.False(PrintService.IsAdditionalOrder(onlyCancelledBefore, sentItemCount: 1));

            var hasEarlierItems = OrderWith(("김치찌개", 1, "Confirmed"), ("콜라", 1, "Confirmed"));
            Assert.True(PrintService.IsAdditionalOrder(hasEarlierItems, sentItemCount: 1));
        }

        [Fact]
        public void 설정이_없으면_미리보기로_시작한다()
        {
            Assert.Equal(PrintMode.Preview, new PrintService().Mode);
        }

        [Fact]
        public async Task 끄기면_문서를_만들지_않고_성공으로_처리한다()
        {
            var service = new PrintService { Mode = PrintMode.Off };

            Assert.True(await service.PrintKitchenOrderAsync(new OrderDTO { OrderNumber = "20260101-001" }, Array.Empty<OrderDetailDTO>()));
            Assert.True(await service.PrintReceiptAsync(new OrderDTO { OrderNumber = "20260101-001" }));
            Assert.True(await service.PrintKitchenCancelAsync(new OrderDTO { OrderNumber = "20260101-001" }, Array.Empty<OrderDetailDTO>(), "고객 변심"));
        }
    }
}
