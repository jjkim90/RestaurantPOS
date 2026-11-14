using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RestaurantPOS.WPF.Controls
{
    /// <summary>Touch-sized − value + control. Commands receive <see cref="CommandParameter"/>.</summary>
    public partial class QuantityStepper : UserControl
    {
        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(nameof(Value), typeof(int), typeof(QuantityStepper), new PropertyMetadata(0));

        public static readonly DependencyProperty DecreaseCommandProperty =
            DependencyProperty.Register(nameof(DecreaseCommand), typeof(ICommand), typeof(QuantityStepper));

        public static readonly DependencyProperty IncreaseCommandProperty =
            DependencyProperty.Register(nameof(IncreaseCommand), typeof(ICommand), typeof(QuantityStepper));

        public static readonly DependencyProperty CommandParameterProperty =
            DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(QuantityStepper));

        public QuantityStepper()
        {
            InitializeComponent();
        }

        public int Value
        {
            get => (int)GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }

        public ICommand? DecreaseCommand
        {
            get => (ICommand?)GetValue(DecreaseCommandProperty);
            set => SetValue(DecreaseCommandProperty, value);
        }

        public ICommand? IncreaseCommand
        {
            get => (ICommand?)GetValue(IncreaseCommandProperty);
            set => SetValue(IncreaseCommandProperty, value);
        }

        public object? CommandParameter
        {
            get => GetValue(CommandParameterProperty);
            set => SetValue(CommandParameterProperty, value);
        }
    }
}
