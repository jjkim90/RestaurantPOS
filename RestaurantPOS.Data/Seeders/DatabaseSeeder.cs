using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Time;
using RestaurantPOS.Data.Context;

namespace RestaurantPOS.Data.Seeders
{
    /// <summary>
    /// 첫 실행 데이터. 메뉴와 테이블에 더해 영업 중인 매장처럼 보이도록 진행 중인 주문과 최근 결제 내역을 만든다.
    /// 시각은 실행 시점 기준의 상대값이라 언제 실행해도 경과시간과 오늘 매출이 자연스럽다.
    /// </summary>
    public class DatabaseSeeder
    {
        private const string SystemSpaceName = "포장/배달/대기";

        private readonly RestaurantContext _context;

        public DatabaseSeeder(RestaurantContext context)
        {
            _context = context;
        }

        /// <summary>데이터가 하나도 없을 때만 채운다. <paramref name="now"/>는 테스트에서 기준 시각을 고정할 때 쓴다.</summary>
        public async Task SeedAsync(DateTime? now = null, int businessDayCutoffHour = BusinessDay.DefaultCutoffHour)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            if (await _context.Spaces.IgnoreQueryFilters().AnyAsync())
            {
                return;
            }

            await SeedAllAsync(now ?? DateTime.Now, businessDayCutoffHour);
            await transaction.CommitAsync();
        }

        /// <summary>모든 데이터를 지우고 데모 데이터로 다시 채운다(시스템 설정의 데모 데이터 초기화).</summary>
        public async Task ResetAsync(DateTime? now = null, int businessDayCutoffHour = BusinessDay.DefaultCutoffHour)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            // 재결제 참조를 먼저 끊고, 외래 키 방향(결제 → 주문 상세 → 주문 → 메뉴·테이블 → 카테고리·공간)대로 지운다.
            await _context.PaymentTransactions.ExecuteUpdateAsync(s => s.SetProperty(p => p.ReferenceTransactionId, (int?)null));
            await _context.PaymentTransactions.ExecuteDeleteAsync();
            await _context.OrderDetails.ExecuteDeleteAsync();
            await _context.Orders.ExecuteDeleteAsync();
            await _context.DailyOrderSequences.ExecuteDeleteAsync();
            await _context.MenuItems.IgnoreQueryFilters().ExecuteDeleteAsync();
            await _context.Categories.IgnoreQueryFilters().ExecuteDeleteAsync();
            await _context.Tables.IgnoreQueryFilters().ExecuteDeleteAsync();
            await _context.Spaces.IgnoreQueryFilters().ExecuteDeleteAsync();
            _context.ChangeTracker.Clear();

            await SeedAllAsync(now ?? DateTime.Now, businessDayCutoffHour);
            await transaction.CommitAsync();
        }

        private async Task SeedAllAsync(DateTime now, int cutoffHour)
        {
            var tables = await SeedSpacesAndTablesAsync(now);
            var menu = await SeedMenuAsync(now);
            await SeedOperationsAsync(now, cutoffHour, tables, menu);
        }

        private async Task<Dictionary<string, Table>> SeedSpacesAndTablesAsync(DateTime now)
        {
            var created = now.AddDays(-30);
            var systemSpace = new Space { SpaceName = SystemSpaceName, IsSystem = true, IsActive = true, CreatedAt = created };
            var hall = new Space { SpaceName = "홀", IsActive = true, CreatedAt = created };
            var terrace = new Space { SpaceName = "테라스", IsActive = true, CreatedAt = created };
            _context.Spaces.AddRange(systemSpace, hall, terrace);
            await _context.SaveChangesAsync();

            var tables = new List<Table>();

            // 포장·배달·대기는 시스템이 관리하는 고정 자리다.
            foreach (var prefix in new[] { "포장", "배달", "대기" })
            {
                for (var i = 1; i <= 5; i++)
                {
                    tables.Add(NewTable(systemSpace, $"{prefix}-{i}", i, editable: false, created));
                }
            }

            for (var i = 1; i <= 10; i++)
            {
                tables.Add(NewTable(hall, $"테이블{i}", i, editable: true, created));
            }

            for (var i = 1; i <= 4; i++)
            {
                tables.Add(NewTable(terrace, $"테라스{i}", i, editable: true, created));
            }

            _context.Tables.AddRange(tables);
            await _context.SaveChangesAsync();
            return tables.ToDictionary(t => t.TableName);
        }

        private static Table NewTable(Space space, string name, int number, bool editable, DateTime created) => new()
        {
            SpaceId = space.SpaceId,
            TableName = name,
            TableNumber = number,
            TableStatus = TableStatus.Available,
            IsEditable = editable,
            CreatedAt = created
        };

        private async Task<Dictionary<string, MenuItem>> SeedMenuAsync(DateTime now)
        {
            var created = now.AddDays(-30);
            var categories = new[]
            {
                new Category { CategoryName = "메인요리", DisplayOrder = 1, IsActive = true, CreatedAt = created },
                new Category { CategoryName = "사이드메뉴", DisplayOrder = 2, IsActive = true, CreatedAt = created },
                new Category { CategoryName = "음료", DisplayOrder = 3, IsActive = true, CreatedAt = created },
                new Category { CategoryName = "디저트", DisplayOrder = 4, IsActive = true, CreatedAt = created }
            };
            _context.Categories.AddRange(categories);
            await _context.SaveChangesAsync();

            // (이름, 가격, 설명, 판매 중)
            var menu = new (Category Category, (string Name, decimal Price, string Description, bool Available)[] Items)[]
            {
                (categories[0], new[]
                {
                    ("김치찌개", 8000m, "얼큰하고 깊은 맛의 김치찌개", true),
                    ("된장찌개", 8000m, "구수한 된장과 신선한 야채", true),
                    ("제육볶음", 9000m, "매콤달콤한 돼지고기 볶음", true),
                    ("불고기", 12000m, "달콤한 간장 양념의 소불고기", true),
                    ("갈비탕", 13000m, "진한 육수의 소갈비탕", true),
                    ("비빔밥", 9000m, "고소한 참기름과 신선한 나물", true),
                    ("냉면", 10000m, "시원한 동치미 육수의 평양냉면", true),
                    ("삼계탕", 15000m, "영계와 인삼, 대추가 들어간 보양식", false),
                    ("해물파전", 14000m, "신선한 해물과 파가 듬뿍", true),
                    ("순두부찌개", 8000m, "부드러운 순두부와 매운 양념", true)
                }),
                (categories[1], new[]
                {
                    ("김치전", 7000m, "바삭한 김치전", true),
                    ("계란찜", 6000m, "부드러운 계란찜", true),
                    ("공기밥", 1000m, "갓 지은 따뜻한 밥", true),
                    ("김치", 2000m, "직접 담근 배추김치", true),
                    ("잡채", 8000m, "고소한 참기름 향의 잡채", true),
                    ("떡갈비", 10000m, "달콤한 양념의 떡갈비", true),
                    ("두부김치", 9000m, "따뜻한 두부와 볶은 김치", true),
                    ("감자전", 6000m, "고소한 감자전", true),
                    ("도토리묵", 7000m, "양념장을 곁들인 도토리묵무침", true),
                    ("멸치볶음", 5000m, "달콤짭짤한 멸치볶음", true)
                }),
                (categories[2], new[]
                {
                    ("콜라", 2000m, "시원한 콜라", true),
                    ("사이다", 2000m, "청량한 사이다", true),
                    ("식혜", 3000m, "전통 음료 식혜", true),
                    ("수정과", 3000m, "계피향 가득한 수정과", true),
                    ("소주", 5000m, "참이슬 소주", true),
                    ("맥주", 4000m, "카스 생맥주", true),
                    ("막걸리", 6000m, "생막걸리 750ml", true),
                    ("매실주", 8000m, "달콤한 매실주", true),
                    ("오렌지주스", 3000m, "100% 오렌지주스", true),
                    ("포도주스", 3000m, "100% 포도주스", true)
                }),
                (categories[3], new[]
                {
                    ("팥빙수", 8000m, "고운 얼음과 달콤한 팥", false),
                    ("호떡", 2000m, "달콤한 꿀이 들어간 호떡", true),
                    ("약과", 3000m, "전통 한과 약과", true),
                    ("유과", 3000m, "바삭한 유과", true),
                    ("떡", 5000m, "모듬떡 세트", true),
                    ("수박화채", 6000m, "시원한 수박화채", true),
                    ("찹쌀도너츠", 3000m, "쫄깃한 찹쌀도너츠", true),
                    ("경단", 4000m, "고소한 콩가루 경단", true),
                    ("인절미", 4000m, "쫄깃한 인절미", true),
                    ("아이스크림", 2000m, "바닐라 아이스크림", true)
                })
            };

            var items = menu
                .SelectMany(group => group.Items.Select(item => new MenuItem
                {
                    CategoryId = group.Category.CategoryId,
                    ItemName = item.Name,
                    Price = item.Price,
                    Description = item.Description,
                    IsAvailable = item.Available,
                    CreatedAt = created
                }))
                .ToList();
            _context.MenuItems.AddRange(items);
            await _context.SaveChangesAsync();
            return items.ToDictionary(i => i.ItemName);
        }

        /// <summary>진행 중인 테이블 주문과 최근 나흘의 결제 내역(취소·재결제·동기화 실패 포함).</summary>
        private async Task SeedOperationsAsync(DateTime now, int cutoffHour, IReadOnlyDictionary<string, Table> tables, IReadOnlyDictionary<string, MenuItem> menu)
        {
            var random = new Random(20261115); // 매번 같은 모양의 데이터
            var orders = new List<Order>();

            // 1) 지금 식사 중인 테이블. 경과시간을 다르게 해서 30분(주황)·60분(빨강) 표시가 모두 보이게 한다.
            var openOrders = new (string Table, int MinutesAgo, (string Menu, int Qty)[] Items)[]
            {
                ("테이블1", 7, new[] { ("김치찌개", 2), ("공기밥", 2), ("콜라", 1) }),
                ("테이블3", 19, new[] { ("불고기", 2), ("공기밥", 2), ("계란찜", 1) }),
                ("테이블4", 36, new[] { ("제육볶음", 1), ("된장찌개", 1), ("소주", 2) }),
                ("테이블6", 52, new[] { ("해물파전", 1), ("막걸리", 2), ("두부김치", 1) }),
                ("테이블8", 74, new[] { ("갈비탕", 3), ("공기밥", 1), ("사이다", 2) }),
                ("테라스2", 28, new[] { ("냉면", 2), ("김치전", 1) }),
                ("포장-1", 9, new[] { ("비빔밥", 2) }),
                ("배달-1", 14, new[] { ("순두부찌개", 1), ("떡갈비", 1) })
            };

            foreach (var (tableName, minutesAgo, items) in openOrders)
            {
                var table = tables[tableName];
                var orderedAt = now.AddMinutes(-minutesAgo);
                var order = NewOrder(table, orderedAt, items.Select(i => (menu[i.Menu], i.Qty)));
                orders.Add(order);

                table.TableStatus = TableStatus.Occupied;
                table.LastOrderTime = orderedAt;
            }

            // 2) 결제를 마친 주문. 오늘은 최근 몇 시간 사이, 지난 사흘은 점심·저녁 영업시간에 고르게 둔다.
            var dineIn = tables.Values.Where(t => t.IsEditable).ToList();
            var takeOut = tables.Values.Where(t => !t.IsEditable && !t.TableName.StartsWith("대기")).ToList();
            var popular = menu.Values.Where(m => m.IsAvailable).ToList();

            var paidOrders = new List<(Order Order, DateTime PaidAt)>();
            var businessDate = BusinessDay.DateOf(now, cutoffHour);
            var dayStart = BusinessDay.StartOf(businessDate, cutoffHour);
            foreach (var paidAt in TodayPaymentTimes(now, dayStart, 14).Concat(PastPaymentTimes(businessDate, random)))
            {
                var table = random.Next(5) == 0 ? takeOut[random.Next(takeOut.Count)] : dineIn[random.Next(dineIn.Count)];
                var lines = Enumerable.Range(0, random.Next(2, 5))
                    .Select(_ => popular[random.Next(popular.Count)])
                    .Distinct()
                    .Select(m => (m, m.Price <= 3000m ? random.Next(1, 4) : random.Next(1, 3)));
                var order = NewOrder(table, paidAt.AddMinutes(-random.Next(25, 56)), lines);
                var method = random.Next(100) < 65 ? "Card" : "Cash";
                Complete(order, method, paidAt);
                orders.Add(order);
                paidOrders.Add((order, paidAt));
            }

            // 3) 결제 내역 화면에서 보여 줄 특별한 경우: 오늘 결제 중 취소 1건, 취소 후 재결제 1건, 동기화 실패 1건.
            var today = paidOrders.Where(p => p.PaidAt >= dayStart).OrderBy(p => p.PaidAt).ToList();
            if (today.Count >= 5)
            {
                var cancelled = today[1];
                var payment = cancelled.Order.PaymentTransactions.Single();
                payment.Status = "Cancelled";
                payment.CancelledDate = Earlier(cancelled.PaidAt.AddMinutes(4), now);
                payment.CancelReason = "고객 요청";
                payment.UpdatedAt = payment.CancelledDate;
                cancelled.Order.Status = "Cancelled";

                var repaid = today[3];
                var first = repaid.Order.PaymentTransactions.Single();
                first.PaymentMethod = "Cash";
                first.Status = "Cancelled";
                first.CancelledDate = Earlier(repaid.PaidAt.AddMinutes(2), now);
                first.CancelReason = "결제 수단 변경";
                first.UpdatedAt = first.CancelledDate;
                repaid.Order.PaymentMethod = "Card";
                repaid.Order.PaymentTransactions.Add(new PaymentTransaction
                {
                    PaymentMethod = "Card",
                    Amount = repaid.Order.TotalAmount,
                    Status = "Completed",
                    SyncStatus = "Synced",
                    PaymentDate = first.CancelledDate.Value,
                    ReferenceTransaction = first,
                    CreatedAt = first.CancelledDate.Value
                });

                var failed = today[^1];
                var failedPayment = failed.Order.PaymentTransactions.Single();
                failedPayment.PaymentMethod = "Card";
                failedPayment.SyncStatus = "Failed";
                failed.Order.PaymentMethod = "Card";
            }

            foreach (var payment in orders.SelectMany(order => order.PaymentTransactions).Where(p => p.PaymentMethod == "Card"))
                payment.Provider = "Demo";

            // 주문번호는 날짜별로 주문 시각 순서대로 매긴다(YYYYMMDD-NNN).
            foreach (var day in orders.GroupBy(o => o.OrderDate.Date))
            {
                var sequence = 1;
                foreach (var order in day.OrderBy(o => o.OrderDate))
                {
                    order.OrderNumber = $"{day.Key:yyyyMMdd}-{sequence++:D3}";
                }
            }

            _context.Orders.AddRange(orders);
            await _context.SaveChangesAsync();
        }

        private static DateTime Earlier(DateTime value, DateTime limit) => value < limit ? value : limit;

        private static Order NewOrder(Table table, DateTime orderedAt, IEnumerable<(MenuItem Menu, int Qty)> lines)
        {
            var order = new Order
            {
                TableId = table.TableId,
                OrderDate = orderedAt,
                Status = "Pending",
                CreatedAt = orderedAt
            };

            foreach (var (menuItem, quantity) in lines)
            {
                order.OrderDetails.Add(new OrderDetail
                {
                    MenuItemId = menuItem.MenuItemId,
                    SoldItemName = menuItem.ItemName,
                    Quantity = quantity,
                    UnitPrice = menuItem.Price,
                    SubTotal = menuItem.Price * quantity,
                    Status = OrderDetailStatus.Confirmed,
                    IsNewItem = false,
                    CreatedAt = orderedAt,
                    ConfirmedAt = orderedAt.AddMinutes(1)
                });
            }

            order.TotalAmount = order.OrderDetails.Sum(d => d.SubTotal);
            return order;
        }

        private static void Complete(Order order, string method, DateTime paidAt)
        {
            order.Status = "Completed";
            order.PaymentMethod = method;
            order.PaymentDate = paidAt;
            order.IsPrinted = true;
            order.UpdatedAt = paidAt;
            order.PaymentTransactions.Add(new PaymentTransaction
            {
                PaymentMethod = method,
                Amount = order.TotalAmount,
                Status = "Completed",
                SyncStatus = "Synced",
                PaymentDate = paidAt,
                CreatedAt = paidAt
            });
        }

        /// <summary>오늘(영업일) 결제 시각. 지금으로부터 최대 6시간 전부터 15분 전 사이에 고르게, 영업일 시작을 넘지 않게 둔다.</summary>
        private static IEnumerable<DateTime> TodayPaymentTimes(DateTime now, DateTime dayStart, int count)
        {
            var start = now.AddHours(-6) > dayStart.AddMinutes(5) ? now.AddHours(-6) : dayStart.AddMinutes(5);
            var end = now.AddMinutes(-15);
            if (end <= start)
            {
                start = dayStart.AddMinutes(1);
                end = now.AddMinutes(-1);
            }

            if (end <= start)
            {
                yield break;
            }

            var step = (end - start).TotalMinutes / count;
            for (var i = 0; i < count; i++)
            {
                yield return start.AddMinutes(step * (i + 0.5));
            }
        }

        /// <summary>지난 사흘의 결제 시각(점심 11:30~14:00, 저녁 17:30~21:30).</summary>
        private static IEnumerable<DateTime> PastPaymentTimes(DateTime businessDate, Random random)
        {
            foreach (var (daysAgo, count) in new[] { (1, 10), (2, 8), (3, 6) })
            {
                var day = businessDate.AddDays(-daysAgo);
                for (var i = 0; i < count; i++)
                {
                    var lunch = i % 2 == 0;
                    var from = day.Add(lunch ? new TimeSpan(11, 30, 0) : new TimeSpan(17, 30, 0));
                    var minutes = random.Next(0, lunch ? 150 : 240);
                    yield return from.AddMinutes(minutes);
                }
            }
        }
    }
}
