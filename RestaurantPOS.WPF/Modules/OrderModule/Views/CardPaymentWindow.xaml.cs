using RestaurantPOS.WPF.Controls;
using Wpf.Ui.Controls;

namespace RestaurantPOS.WPF.Modules.OrderModule.Views
{
    /// <summary>Hosts the TossPayments widget (WebView2) for one card payment.</summary>
    public partial class CardPaymentWindow : FluentWindow
    {
        public CardPaymentWindow(decimal amount)
        {
            InitializeComponent();
            AmountText.Text = $"{amount:N0}원";
        }

        public PaymentWebView PaymentView => PaymentWebViewControl;
    }
}
