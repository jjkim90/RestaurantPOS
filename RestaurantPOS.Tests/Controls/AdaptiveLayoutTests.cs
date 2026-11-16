using RestaurantPOS.WPF.Infrastructure.Controls;

namespace RestaurantPOS.Tests.Controls
{
    /// <summary>창 크기에 따른 컴팩트 전환과 격자의 열 수 계산.</summary>
    public sealed class AdaptiveLayoutTests
    {
        [Theory]
        [InlineData(1920, 1080, false)]
        [InlineData(1600, 852, false)]
        [InlineData(1366, 720, true)]    // 1366×768에서 작업 표시줄을 뺀 최대화 창
        [InlineData(1024, 720, true)]    // 15인치 POS(1024×768)의 최대화 창
        [InlineData(1024, 768, true)]
        [InlineData(1199, 1000, true)]
        [InlineData(1200, 800, false)]
        public void 창이_좁거나_낮으면_컴팩트_배치로_바꾼다(double width, double height, bool expected)
        {
            Assert.Equal(expected, Compact.ShouldBeCompact(width, height));
        }

        [Theory]
        // 주문 화면 메뉴 타일: 평소 값(176~240, 간격 14)
        [InlineData(1416, 176, 240, 14, 6)]   // 1920 폭
        [InlineData(862, 176, 240, 14, 4)]    // 1366 폭
        [InlineData(520, 176, 240, 14, 2)]    // 1024 폭, 주문 패널이 460일 때(개선 전)
        // 컴팩트 값(136~158, 간격 12)
        [InlineData(611, 136, 158, 12, 4)]    // 1024 폭, 주문 패널이 36%일 때
        [InlineData(862, 136, 158, 12, 5)]    // 1366 폭
        // 테이블 카드: 평소 값(240~320, 간격 16)과 컴팩트 값(200~250, 간격 12)
        [InlineData(1872, 240, 320, 16, 6)]
        [InlineData(976, 240, 320, 16, 3)]
        [InlineData(976, 200, 250, 12, 4)]
        [InlineData(1318, 200, 250, 12, 6)]
        public void 격자는_칸이_최대_폭을_넘지_않는_가장_적은_열_수를_쓴다(double width, double min, double max, double spacing, int expectedColumns)
        {
            var (columns, itemWidth) = AdaptiveGrid.Layout(width, min, max, spacing);

            Assert.Equal(expectedColumns, columns);
            Assert.True(itemWidth >= min || columns == 1);
            Assert.Equal(width, columns * itemWidth + (columns - 1) * spacing, precision: 6);
        }
    }
}
