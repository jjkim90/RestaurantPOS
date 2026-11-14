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
        }
    }
}
