using System.Windows.Documents;
using System.Windows.Media;
using RestaurantPOS.Services;
using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Infrastructure.Printing
{
    /// <summary>출력 문서를 앱 다이얼로그 위에 영수증 용지 모양으로 띄운다.</summary>
    public sealed class PrintPreviewHost : IPrintPreview
    {
        private readonly IAppDialogService _dialogs;

        public PrintPreviewHost(IAppDialogService dialogs)
        {
            _dialogs = dialogs;
        }

        public void Show(string title, FlowDocument document)
        {
            // 용지는 테마와 상관없이 흰 바탕에 검은 글씨로 보여 준다.
            document.Background = Brushes.White;
            document.Foreground = Brushes.Black;
            _ = _dialogs.ShowAsync(new PrintPreviewViewModel(title, document));
        }
    }
}
