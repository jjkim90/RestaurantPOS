using RestaurantPOS.Core.Time;
using RestaurantPOS.WPF.Infrastructure.Preferences;

namespace RestaurantPOS.WPF.Infrastructure.Time
{
    /// <summary>화면이 쓰는 현재 시각과 영업일. 마감 시각은 시스템 설정에서 고른 값을 따른다.</summary>
    public interface IBusinessClock
    {
        DateTime Now { get; }

        /// <summary>영업일 마감 시각(0~6시).</summary>
        int CutoffHour { get; }

        /// <summary>지금이 속한 영업일(날짜).</summary>
        DateTime Today { get; }

        DateTime StartOf(DateTime businessDate);

        DateTime EndOf(DateTime businessDate);
    }

    public sealed class BusinessClock : IBusinessClock
    {
        private readonly TimeProvider _timeProvider;
        private readonly IUserPreferences _preferences;

        public BusinessClock(TimeProvider timeProvider, IUserPreferences preferences)
        {
            _timeProvider = timeProvider;
            _preferences = preferences;
        }

        public DateTime Now => _timeProvider.GetLocalNow().DateTime;

        public int CutoffHour => _preferences.BusinessDayCutoffHour;

        public DateTime Today => BusinessDay.DateOf(Now, CutoffHour);

        public DateTime StartOf(DateTime businessDate) => BusinessDay.StartOf(businessDate, CutoffHour);

        public DateTime EndOf(DateTime businessDate) => BusinessDay.EndOf(businessDate, CutoffHour);
    }
}
