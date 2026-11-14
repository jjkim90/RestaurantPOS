using System.Windows.Controls;

namespace RestaurantPOS.WPF.Controls
{
    /// <summary>Overlay layer that renders <see cref="Infrastructure.Dialogs.IAppDialogService.Dialogs"/>.</summary>
    public partial class DialogHost : UserControl
    {
        public DialogHost()
        {
            InitializeComponent();
        }
    }
}
