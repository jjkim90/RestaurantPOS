using System.Windows.Controls;

namespace RestaurantPOS.WPF.Modules.TableModule.Views
{
    /// <summary>Table form content for the in-app dialog layer.</summary>
    public partial class TableEditDialog : UserControl
    {
        public TableEditDialog()
        {
            InitializeComponent();
            Loaded += (_, _) => NameBox.Focus();
        }
    }
}
