namespace RestaurantPOS.Core.Time
{
    /// <summary>
    /// 영업일 계산. 마감 시각이 05:00이면 11월 15일 영업일은 15일 05:00부터 16일 04:59:59까지다.
    /// 자정을 넘겨 영업하는 매장에서 '오늘 매출'이 영업 도중 0으로 돌아가지 않게 한다.
    /// </summary>
    public static class BusinessDay
    {
        public const int DefaultCutoffHour = 5;
        public const int MaxCutoffHour = 6;

        /// <summary>저장된 값이 없거나 범위를 벗어나면 기본값(05시)으로 맞춘다.</summary>
        public static int NormalizeCutoffHour(int? hour) => hour is >= 0 and <= MaxCutoffHour ? hour.Value : DefaultCutoffHour;

        /// <summary>어떤 시각이 속한 영업일(날짜).</summary>
        public static DateTime DateOf(DateTime moment, int cutoffHour) => moment.AddHours(-cutoffHour).Date;

        /// <summary>영업일의 첫 순간.</summary>
        public static DateTime StartOf(DateTime businessDate, int cutoffHour) => businessDate.Date.AddHours(cutoffHour);

        /// <summary>영업일의 마지막 순간(다음 영업일이 시작되기 직전).</summary>
        public static DateTime EndOf(DateTime businessDate, int cutoffHour) => StartOf(businessDate.Date.AddDays(1), cutoffHour).AddTicks(-1);
    }
}
