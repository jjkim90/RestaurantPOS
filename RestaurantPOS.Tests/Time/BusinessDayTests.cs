using RestaurantPOS.Core.Time;
using RestaurantPOS.Tests.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Time;

namespace RestaurantPOS.Tests.Time
{
    public class BusinessDayTests
    {
        [Theory]
        [InlineData("2026-11-15 00:50", 5, "2026-11-14")]
        [InlineData("2026-11-15 04:59", 5, "2026-11-14")]
        [InlineData("2026-11-15 05:00", 5, "2026-11-15")]
        [InlineData("2026-11-15 23:59", 5, "2026-11-15")]
        [InlineData("2026-11-15 00:50", 0, "2026-11-15")]
        public void 마감_시각_전의_새벽은_전날_영업일이다(string moment, int cutoffHour, string expected)
        {
            Assert.Equal(DateTime.Parse(expected), BusinessDay.DateOf(DateTime.Parse(moment), cutoffHour));
        }

        [Fact]
        public void 영업일은_마감_시각에_시작해_다음_날_마감_직전에_끝난다()
        {
            var day = new DateTime(2026, 11, 14);

            Assert.Equal(new DateTime(2026, 11, 14, 5, 0, 0), BusinessDay.StartOf(day, 5));
            Assert.Equal(new DateTime(2026, 11, 15, 5, 0, 0).AddTicks(-1), BusinessDay.EndOf(day, 5));
            Assert.Equal(day, BusinessDay.StartOf(day, 0));
            Assert.Equal(day.AddDays(1).AddTicks(-1), BusinessDay.EndOf(day, 0));
        }

        [Theory]
        [InlineData(null, 5)]
        [InlineData(-1, 5)]
        [InlineData(7, 5)]
        [InlineData(0, 0)]
        [InlineData(6, 6)]
        public void 저장된_값이_없거나_범위를_벗어나면_기본_마감_시각을_쓴다(int? stored, int expected)
        {
            Assert.Equal(expected, BusinessDay.NormalizeCutoffHour(stored));
        }

        [Fact]
        public void 화면_시계는_설정한_마감_시각으로_오늘을_정하고_설정을_바꾸면_바로_따른다()
        {
            var preferences = new FakeUserPreferences { BusinessDayCutoffHour = 5 };
            var clock = new BusinessClock(new FixedTimeProvider(new DateTime(2026, 11, 15, 0, 50, 0)), preferences);

            Assert.Equal(new DateTime(2026, 11, 15, 0, 50, 0), clock.Now);
            Assert.Equal(new DateTime(2026, 11, 14), clock.Today);
            Assert.Equal(new DateTime(2026, 11, 14, 5, 0, 0), clock.StartOf(clock.Today));

            preferences.BusinessDayCutoffHour = 0;

            Assert.Equal(new DateTime(2026, 11, 15), clock.Today);
        }
    }
}
