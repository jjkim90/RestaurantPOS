using System.Windows.Controls;

namespace RestaurantPOS.WPF.Controls
{
    /// <summary>Bottom-center toast layer that renders <see cref="Infrastructure.Dialogs.IToastService.Toasts"/>.</summary>
    public partial class ToastHost : UserControl
    {
        public ToastHost()
        {
            InitializeComponent();
        }
    }
}
