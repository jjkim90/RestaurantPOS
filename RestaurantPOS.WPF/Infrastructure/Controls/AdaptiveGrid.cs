using System.Windows;
using System.Windows.Controls;

namespace RestaurantPOS.WPF.Infrastructure.Controls
{
    /// <summary>
    /// Lays items out in equal columns that fill the available width. The column count keeps each item
    /// between <see cref="MinItemWidth"/> and <see cref="MaxItemWidth"/>, so cards neither shrink below a
    /// touch-friendly size nor stretch across wide screens.
    /// 컴팩트 배치(<see cref="Compact"/>)에서는 Compact* 값이 지정돼 있으면 그 값으로 더 촘촘히 놓는다.
    /// </summary>
    public class AdaptiveGrid : Panel
    {
        public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
            nameof(MinItemWidth), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(220d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty MaxItemWidthProperty = DependencyProperty.Register(
            nameof(MaxItemWidth), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(320d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
            nameof(ItemHeight), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(160d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
            nameof(Spacing), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(16d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        // 컴팩트 배치에서 쓸 값. 0이면 평소 값을 그대로 쓴다.
        public static readonly DependencyProperty CompactMinItemWidthProperty = DependencyProperty.Register(
            nameof(CompactMinItemWidth), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty CompactMaxItemWidthProperty = DependencyProperty.Register(
            nameof(CompactMaxItemWidth), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty CompactItemHeightProperty = DependencyProperty.Register(
            nameof(CompactItemHeight), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty CompactSpacingProperty = DependencyProperty.Register(
            nameof(CompactSpacing), typeof(double), typeof(AdaptiveGrid),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinItemWidth
        {
            get => (double)GetValue(MinItemWidthProperty);
            set => SetValue(MinItemWidthProperty, value);
        }

        public double MaxItemWidth
        {
            get => (double)GetValue(MaxItemWidthProperty);
            set => SetValue(MaxItemWidthProperty, value);
        }

        public double ItemHeight
        {
            get => (double)GetValue(ItemHeightProperty);
            set => SetValue(ItemHeightProperty, value);
        }

        public double Spacing
        {
            get => (double)GetValue(SpacingProperty);
            set => SetValue(SpacingProperty, value);
        }

        public double CompactMinItemWidth
        {
            get => (double)GetValue(CompactMinItemWidthProperty);
            set => SetValue(CompactMinItemWidthProperty, value);
        }

        public double CompactMaxItemWidth
        {
            get => (double)GetValue(CompactMaxItemWidthProperty);
            set => SetValue(CompactMaxItemWidthProperty, value);
        }

        public double CompactItemHeight
        {
            get => (double)GetValue(CompactItemHeightProperty);
            set => SetValue(CompactItemHeightProperty, value);
        }

        public double CompactSpacing
        {
            get => (double)GetValue(CompactSpacingProperty);
            set => SetValue(CompactSpacingProperty, value);
        }

        private bool UseCompact => Compact.GetIsCompact(this);

        private double EffectiveMinItemWidth => UseCompact && CompactMinItemWidth > 0 ? CompactMinItemWidth : MinItemWidth;
        private double EffectiveMaxItemWidth => UseCompact && CompactMaxItemWidth > 0 ? CompactMaxItemWidth : MaxItemWidth;
        private double EffectiveItemHeight => UseCompact && CompactItemHeight > 0 ? CompactItemHeight : ItemHeight;
        private double EffectiveSpacing => UseCompact && CompactSpacing > 0 ? CompactSpacing : Spacing;

        protected override Size MeasureOverride(Size availableSize)
        {
            var spacing = EffectiveSpacing;
            var itemHeight = EffectiveItemHeight;
            var width = double.IsInfinity(availableSize.Width) ? EffectiveMaxItemWidth * 4 + spacing * 3 : availableSize.Width;
            var (columns, itemWidth) = Layout(width, EffectiveMinItemWidth, EffectiveMaxItemWidth, spacing);
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(itemWidth, itemHeight));
            }

            var rows = (InternalChildren.Count + columns - 1) / columns;
            var height = rows == 0 ? 0 : rows * itemHeight + (rows - 1) * spacing;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var spacing = EffectiveSpacing;
            var itemHeight = EffectiveItemHeight;
            var (columns, itemWidth) = Layout(finalSize.Width, EffectiveMinItemWidth, EffectiveMaxItemWidth, spacing);
            for (var i = 0; i < InternalChildren.Count; i++)
            {
                var row = i / columns;
                var column = i % columns;
                var x = column * (itemWidth + spacing);
                var y = row * (itemHeight + spacing);
                InternalChildren[i].Arrange(new Rect(x, y, itemWidth, itemHeight));
            }

            return finalSize;
        }

        /// <summary>
        /// 열 수와 한 칸의 폭. 칸이 최대 폭을 넘지 않는 가장 적은 열 수를 고르되, 최소 폭 아래로는 줄이지 않는다.
        /// </summary>
        internal static (int Columns, double ItemWidth) Layout(double width, double minItemWidth, double maxItemWidth, double spacing)
        {
            var maxColumns = Math.Max(1, (int)Math.Floor((width + spacing) / (minItemWidth + spacing)));
            var minColumns = Math.Max(1, (int)Math.Ceiling((width + spacing) / (maxItemWidth + spacing)));
            var columns = Math.Clamp(minColumns, 1, maxColumns);
            var itemWidth = Math.Max(0, (width - (columns - 1) * spacing) / columns);
            return (columns, itemWidth);
        }
    }
}
