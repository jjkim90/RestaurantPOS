using System.Windows;
using System.Windows.Controls;

namespace RestaurantPOS.WPF.Modules.MenuModule.Views
{
    /// <summary>Category form content for the in-app dialog layer.</summary>
    public partial class CategoryEditDialog : UserControl
    {
        public CategoryEditDialog()
        {
            InitializeComponent();
            Loaded += (_, _) => NameBox.Focus();
        }
    }
}
