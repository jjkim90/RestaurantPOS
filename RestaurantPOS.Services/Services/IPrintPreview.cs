using System.Windows.Documents;

namespace RestaurantPOS.Services
{
    /// <summary>출력 방식이 미리보기일 때 문서를 화면에 띄우는 곳. WPF 셸이 구현한다.</summary>
    public interface IPrintPreview
    {
        /// <summary>문서를 띄우고 바로 돌아온다. 닫힐 때까지 기다리지 않으므로 주문·결제 처리를 막지 않는다.</summary>
        void Show(string title, FlowDocument document);
    }
}
