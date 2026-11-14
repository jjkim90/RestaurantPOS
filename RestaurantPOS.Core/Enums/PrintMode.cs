namespace RestaurantPOS.Core.Enums
{
    /// <summary>영수증과 주방 주문서를 내보내는 방식.</summary>
    public enum PrintMode
    {
        /// <summary>기본 프린터로 바로 출력한다.</summary>
        Printer,

        /// <summary>프린터 대신 화면에 미리보기로 띄운다(기본값, 프린터 없이 시연 가능).</summary>
        Preview,

        /// <summary>출력하지 않는다.</summary>
        Off
    }
}
