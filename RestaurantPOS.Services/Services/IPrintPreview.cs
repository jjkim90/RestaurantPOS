using System.Windows.Documents;

namespace RestaurantPOS.Services
{
    /// <summary>출력 방식이 미리보기일 때 문서를 화면에 띄우는 곳. WPF 셸이 구현한다.</summary>
    public interface IPrintPreview
    {
        /// <summary>문서를 띄우고 바로 돌아온다. 닫힐 때까지 기다리지 않으므로 주문·결제 처리를 막지 않는다.</summary>
        void Show(string title, FlowDocument document);

        /// <summary>
        /// 문서를 바로 띄우지 않고 "보기"를 누르면 열리게 건넨다. 주방 주문서처럼 주문할 때마다 생기는 문서가
        /// 매번 화면을 가려 닫기를 누르게 하지 않기 위해서다.
        /// </summary>
        void Offer(string title, FlowDocument document);
    }
}
