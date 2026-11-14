using System.Windows.Controls;

namespace RestaurantPOS.WPF.Modules.MenuModule.Views
{
    /// <summary>Menu item form content for the in-app dialog layer.</summary>
    public partial class MenuItemEditDialog : UserControl
    {
        public MenuItemEditDialog()
        {
            InitializeComponent();
            Loaded += (_, _) => NameBox.Focus();
        }
    }
}
