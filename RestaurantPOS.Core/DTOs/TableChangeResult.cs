namespace RestaurantPOS.Core.DTOs
{
    /// <summary>테이블 이동(또는 합석) 결과.</summary>
    /// <param name="Order">옮긴 뒤의 주문(합석이면 합쳐진 대상 테이블의 주문).</param>
    /// <param name="MovedItems">자리를 옮긴 메뉴. 주방 주문서에 찍는다.</param>
    /// <param name="FromTableName">원래 테이블.</param>
    /// <param name="ToTableName">옮겨 간 테이블.</param>
    /// <param name="Merged">사용 중인 테이블과 합쳤으면 true.</param>
    /// <param name="Printed">주방 주문서 출력에 성공했는지.</param>
    public sealed record TableChangeResult(
        OrderDTO Order,
        IReadOnlyList<OrderDetailDTO> MovedItems,
        string FromTableName,
        string ToTableName,
        bool Merged,
        bool Printed);
}
