namespace RestaurantPOS.Core.DTOs
{
    /// <summary>
    /// 주방 전송 결과. 주문 저장과 주방 주문서 출력은 따로 성공·실패할 수 있어서, 출력이 안 됐을 때
    /// 화면이 알리고 같은 메뉴로 다시 출력할 수 있게 보낸 항목과 출력 여부를 함께 돌려준다.
    /// </summary>
    /// <param name="Order">전송 뒤의 주문.</param>
    /// <param name="SentItems">이번에 주방으로 보낸 항목.</param>
    /// <param name="Printed">주방 주문서 출력에 성공했는지(보낼 항목이 없었으면 true).</param>
    public sealed record KitchenSendResult(OrderDTO Order, IReadOnlyList<OrderDetailDTO> SentItems, bool Printed);
}
