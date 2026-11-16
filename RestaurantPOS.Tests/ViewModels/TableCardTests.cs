using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.WPF.Modules.TableModule.ViewModels;

namespace RestaurantPOS.Tests.ViewModels
{
    /// <summary>테이블 카드에 보이는 글자.</summary>
    public sealed class TableCardTests
    {
        private static TableViewModel Card(params (string Menu, int Quantity)[] lines) => new(new TableDto
        {
            TableId = 1,
            TableName = "테이블1",
            TableStatus = TableStatus.Occupied,
            IsEditable = true,
            OccupiedSince = DateTime.Now.AddMinutes(-5),
            CurrentOrderDetails = lines.Select(l => new OrderDetailDto { MenuItemName = l.Menu, Quantity = l.Quantity }).ToList()
        });

        [Fact]
        public void 메뉴_요약은_가짓수는_종으로_수량은_개로_적는다()
        {
            Assert.Equal("김치찌개 외 2종 · 5개", Card(("김치찌개", 2), ("공기밥", 2), ("콜라", 1)).MenuSummary);
        }

        [Fact]
        public void 메뉴가_한_가지면_이름과_수량만_적는다()
        {
            Assert.Equal("비빔밥 2개", Card(("비빔밥", 2)).MenuSummary);
        }

        [Fact]
        public void 같은_메뉴를_추가_주문해도_한_종으로_세고_수량은_합친다()
        {
            Assert.Equal("소주 3개", Card(("소주", 2), ("소주", 1)).MenuSummary);
            Assert.Equal("소주 외 1종 · 4개", Card(("소주", 2), ("파전", 1), ("소주", 1)).MenuSummary);
        }

        [Theory]
        [InlineData(true, TableStatus.Available, "빈 테이블")]
        [InlineData(true, TableStatus.Occupied, "사용중")]
        [InlineData(false, TableStatus.Available, "비어 있음")]
        [InlineData(false, TableStatus.Occupied, "접수")]
        public void 포장_배달_대기_자리는_테이블과_다른_말로_상태를_적는다(bool isDiningTable, TableStatus status, string expected)
        {
            var card = new TableViewModel(new TableDto { TableName = isDiningTable ? "테이블1" : "포장-1", TableStatus = status, IsEditable = isDiningTable });

            Assert.Equal(!isDiningTable, card.IsSystemSlot);
            Assert.Equal(expected, card.StatusText);
        }

        [Fact]
        public void 주문이_없으면_요약을_비운다()
        {
            Assert.Equal(string.Empty, Card().MenuSummary);
        }
    }
}
