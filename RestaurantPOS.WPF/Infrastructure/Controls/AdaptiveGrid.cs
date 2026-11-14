using System.Windows;
using System.Windows.Controls;

namespace RestaurantPOS.WPF.Infrastructure.Controls
{
    /// <summary>
    /// Lays items out in equal columns that fill the available width. The column count keeps each item
    /// between <see cref="MinItemWidth"/> and <see cref="MaxItemWidth"/>, so cards neither shrink below a
    /// touch-friendly size nor stretch across wide screens.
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

        protected override Size MeasureOverride(Size availableSize)
        {
            var width = double.IsInfinity(availableSize.Width) ? MaxItemWidth * 4 + Spacing * 3 : availableSize.Width;
            var (columns, itemWidth) = Layout(width);
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(itemWidth, ItemHeight));
            }

            var rows = (InternalChildren.Count + columns - 1) / columns;
            var height = rows == 0 ? 0 : rows * ItemHeight + (rows - 1) * Spacing;
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var (columns, itemWidth) = Layout(finalSize.Width);
            for (var i = 0; i < InternalChildren.Count; i++)
            {
                var row = i / columns;
                var column = i % columns;
                var x = column * (itemWidth + Spacing);
                var y = row * (ItemHeight + Spacing);
                InternalChildren[i].Arrange(new Rect(x, y, itemWidth, ItemHeight));
            }

            return finalSize;
        }

        private (int Columns, double ItemWidth) Layout(double width)
        {
            var maxColumns = Math.Max(1, (int)Math.Floor((width + Spacing) / (MinItemWidth + Spacing)));
            var minColumns = Math.Max(1, (int)Math.Ceiling((width + Spacing) / (MaxItemWidth + Spacing)));
            var columns = Math.Clamp(minColumns, 1, maxColumns);
            var itemWidth = Math.Max(0, (width - (columns - 1) * Spacing) / columns);
            return (columns, itemWidth);
        }
    }
}
