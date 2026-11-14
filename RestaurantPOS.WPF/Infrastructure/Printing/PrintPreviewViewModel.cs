using System.Windows.Documents;
using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Infrastructure.Printing
{
    /// <summary>출력 미리보기 다이얼로그 내용. PrintPreviewView가 그린다.</summary>
    public sealed class PrintPreviewViewModel : BindableBase, IDialogContent
    {
        public PrintPreviewViewModel(string title, FlowDocument document)
        {
            Title = title;
            Document = document;
            CloseCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title { get; }

        public FlowDocument Document { get; }

        public DelegateCommand CloseCommand { get; }
    }
}
