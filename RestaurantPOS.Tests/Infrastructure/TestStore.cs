using RestaurantPOS.Core.Entities;
using RestaurantPOS.Data.Context;

namespace RestaurantPOS.Tests.Infrastructure
{
    /// <summary>테스트용 최소 매장: 홀 1개, 테이블 2개, 메뉴 3개.</summary>
    public sealed class TestStore
    {
        public required Table Table1 { get; init; }

        public required Table Table2 { get; init; }

        /// <summary>김치찌개 8,000원</summary>
        public required MenuItem Kimchi { get; init; }

        /// <summary>불고기 12,000원</summary>
        public required MenuItem Bulgogi { get; init; }

        /// <summary>콜라 2,000원</summary>
        public required MenuItem Cola { get; init; }

        public static TestStore Create(RestaurantContext context)
        {
            var hall = new Space { SpaceName = "홀", IsActive = true };
            var category = new Category { CategoryName = "메인요리", DisplayOrder = 1, IsActive = true };
            context.Spaces.Add(hall);
            context.Categories.Add(category);
            context.SaveChanges();

            var table1 = new Table { SpaceId = hall.SpaceId, TableName = "테이블1", TableNumber = 1 };
            var table2 = new Table { SpaceId = hall.SpaceId, TableName = "테이블2", TableNumber = 2 };
            var kimchi = new MenuItem { CategoryId = category.CategoryId, ItemName = "김치찌개", Price = 8000m };
            var bulgogi = new MenuItem { CategoryId = category.CategoryId, ItemName = "불고기", Price = 12000m };
            var cola = new MenuItem { CategoryId = category.CategoryId, ItemName = "콜라", Price = 2000m };
            context.Tables.AddRange(table1, table2);
            context.MenuItems.AddRange(kimchi, bulgogi, cola);
            context.SaveChanges();

            return new TestStore { Table1 = table1, Table2 = table2, Kimchi = kimchi, Bulgogi = bulgogi, Cola = cola };
        }

        /// <summary>결제하기 전에 통째로 취소한 주문(메뉴 한 줄이 사유와 함께 취소로 남는다).</summary>
        public static Order VoidedOrder(Table table, string orderNumber, DateTime voidedAt, MenuItem menu, int quantity, string reason)
        {
            var order = new Order
            {
                TableId = table.TableId,
                OrderNumber = orderNumber,
                OrderDate = voidedAt.AddMinutes(-20),
                TotalAmount = 0m,
                Status = "Cancelled",
                UpdatedAt = voidedAt
            };
            order.OrderDetails.Add(new OrderDetail
            {
                MenuItemId = menu.MenuItemId,
                Quantity = quantity,
                UnitPrice = menu.Price,
                SubTotal = menu.Price * quantity,
                Status = Core.Enums.OrderDetailStatus.Cancelled,
                Note = reason
            });
            return order;
        }

        /// <summary>결제까지 마친 주문(결제 1건)을 만든다. 취소 상태면 주문도 취소로 둔다.</summary>
        public static Order PaidOrder(Table table, string orderNumber, DateTime paidAt, decimal amount, string method,
            string paymentStatus = "Completed", string syncStatus = "Synced")
        {
            var order = new Order
            {
                TableId = table.TableId,
                OrderNumber = orderNumber,
                OrderDate = paidAt.AddMinutes(-30),
                TotalAmount = amount,
                Status = paymentStatus == "Cancelled" ? "Cancelled" : "Completed",
                PaymentMethod = method,
                PaymentDate = paidAt
            };
            order.PaymentTransactions.Add(new PaymentTransaction
            {
                PaymentMethod = method,
                Provider = method == "Card" ? "Demo" : null,
                Amount = amount,
                Status = paymentStatus,
                SyncStatus = syncStatus,
                PaymentDate = paidAt
            });
            return order;
        }
    }
}
