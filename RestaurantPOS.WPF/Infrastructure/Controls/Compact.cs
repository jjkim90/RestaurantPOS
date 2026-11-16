using System.Windows;

namespace RestaurantPOS.WPF.Infrastructure.Controls
{
    /// <summary>
    /// 작은 화면용 컴팩트 배치. 셸 창이 자기 크기를 보고 IsCompact를 정하면, 상속되는 붙임 속성이라
    /// 그 아래의 모든 화면이 스타일 트리거와 <see cref="AdaptiveGrid"/>로 따라 줄어든다.
    /// 직원이 설정을 고르지 않아도 15인치 POS(1024×768)나 1366×768에서 자동으로 켜지고, 큰 화면은 그대로다.
    /// </summary>
    public static class Compact
    {
        /// <summary>이보다 좁으면 컴팩트.</summary>
        public const double WidthThreshold = 1200;

        /// <summary>이보다 낮으면 컴팩트.</summary>
        public const double HeightThreshold = 800;

        public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached(
            "IsCompact", typeof(bool), typeof(Compact),
            new FrameworkPropertyMetadata(false,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static bool GetIsCompact(DependencyObject element) => (bool)element.GetValue(IsCompactProperty);

        public static void SetIsCompact(DependencyObject element, bool value) => element.SetValue(IsCompactProperty, value);

        /// <summary>창 크기(장치 독립 픽셀)로 컴팩트 여부를 정한다.</summary>
        public static bool ShouldBeCompact(double windowWidth, double windowHeight) =>
            windowWidth < WidthThreshold || windowHeight < HeightThreshold;
    }
}
