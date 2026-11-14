using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Controls.Dialogs
{
    public partial class MessageDialogView : UserControl
    {
        public MessageDialogView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        // Focus the safe choice: the confirm button normally, the cancel button for destructive actions.
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var target = DataContext is MessageDialogViewModel { IsDestructive: true, ShowCancel: true }
                ? CancelButton
                : ConfirmButton;
            target.Focus();
            Keyboard.Focus(target);
        }
    }
}
