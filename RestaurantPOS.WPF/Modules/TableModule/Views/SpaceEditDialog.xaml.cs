using System.Windows.Controls;

namespace RestaurantPOS.WPF.Modules.TableModule.Views
{
    /// <summary>Hall form content for the in-app dialog layer.</summary>
    public partial class SpaceEditDialog : UserControl
    {
        public SpaceEditDialog()
        {
            InitializeComponent();
            Loaded += (_, _) => NameBox.Focus();
        }
    }
}
