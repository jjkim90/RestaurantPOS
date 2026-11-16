using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Serilog;

namespace RestaurantPOS.Services
{
    public class PrintService : IPrintService
    {
        /// <summary>매장 정보를 정하지 않았을 때 영수증에 찍는 예시 값.</summary>
        public const string DefaultStoreName = "맛있는 식당";
        public const string DefaultStorePhone = "02-1234-5678";
        private const string SEPARATOR_LINE = "=====================================";
        private const string DASH_LINE = "-------------------------------------";
        private const double KITCHEN_RULE_FONT_SIZE = 12; // 주방 주문서 본문(14pt)에서도 구분선이 한 줄에 들어가게
        private readonly IPrintPreview? _preview;

        public PrintService(IConfiguration? configuration = null, IPrintPreview? preview = null)
        {
            _preview = preview;
            Mode = ReadMode(configuration);
        }

        /// <summary>현재 출력 방식. 시스템 설정에서 바꾸면 다음 출력부터 바로 반영된다.</summary>
        public PrintMode Mode { get; set; }

        public string StoreName { get; set; } = DefaultStoreName;

        public string StorePhone { get; set; } = DefaultStorePhone;

        /// <summary>
        /// Printing:Mode(Printer·Preview·Off)를 읽는다. 값이 없으면 이전 설정 PrinterSettings:DisablePrinting을 따르고,
        /// 그것도 없으면 프린터 없이 시연할 수 있도록 미리보기로 둔다.
        /// </summary>
        public static PrintMode ReadMode(IConfiguration? configuration)
        {
            var text = configuration?["Printing:Mode"];
            if (!string.IsNullOrWhiteSpace(text) && Enum.TryParse<PrintMode>(text.Trim(), true, out var mode) && Enum.IsDefined(mode))
            {
                return mode;
            }

            if (configuration?.GetValue<bool>("PrinterSettings:DisablePrinting") == true)
            {
                return PrintMode.Off;
            }

            return PrintMode.Preview;
        }

        public Task<bool> PrintReceiptAsync(OrderDTO order)
        {
            return OutputAsync($"영수증 - {order.OrderNumber}", "영수증", () => CreateReceiptDocument(order));
        }

        public Task<bool> ReprintReceiptAsync(OrderDTO order)
        {
            return OutputAsync($"영수증 - {order.OrderNumber} (재출력)", "영수증 재출력", () => CreateReceiptDocument(order, true));
        }

        public Task<bool> PrintReceiptForPaymentHistoryAsync(PaymentHistoryDTO paymentHistory)
        {
            // PaymentHistoryDTO를 OrderDTO로 변환
            var order = new OrderDTO
            {
                OrderId = paymentHistory.OrderId,
                OrderNumber = paymentHistory.OrderNumber,
                TableId = paymentHistory.TableId,
                TableName = paymentHistory.TableName ?? string.Empty,
                OrderDate = paymentHistory.OrderDate,
                TotalAmount = paymentHistory.TotalAmount,
                Status = paymentHistory.OrderStatus,
                PaymentDate = paymentHistory.OrderDate,
                PaymentMethod = paymentHistory.PaymentTransactions?.FirstOrDefault()?.PaymentMethod ?? "Cash",
                OrderDetails = paymentHistory.OrderDetails,
                // 복합 결제 정보를 위해 PaymentTransactions도 전달
                PaymentTransactions = paymentHistory.PaymentTransactions
            };

            return OutputAsync($"영수증 - {order.OrderNumber} (재출력)", "영수증 재출력",
                () => CreateReceiptDocument(order, true, paymentHistory.PaymentTransactions));
        }

        public Task<bool> PrintKitchenOrderAsync(OrderDTO order, IEnumerable<OrderDetailDTO> newItems)
        {
            var items = newItems.ToList();

            // 이미 주방에 보낸 메뉴가 있으면 이번 주문서는 추가분이다. 주문서에는 이번에 보내는 메뉴만 찍는다.
            var isAddition = IsAdditionalOrder(order, items.Count);
            return OutputAsync($"주방주문서 - {order.OrderNumber}", isAddition ? "주방 주문서 (추가)" : "주방 주문서",
                () => CreateKitchenOrderDocument(order, items, isAddition), quietPreview: true);
        }

        public Task<bool> PrintKitchenCancelAsync(OrderDTO order, IEnumerable<OrderDetailDTO> cancelledItems, string reason)
        {
            var items = cancelledItems.ToList();
            return OutputAsync($"주방취소 - {order.OrderNumber}", "주방 주문서 (취소)",
                () => CreateKitchenCancelDocument(order, items, reason), quietPreview: true);
        }

        public Task<bool> PrintKitchenTableChangeAsync(OrderDTO order, IEnumerable<OrderDetailDTO> movedItems, string fromTableName, string toTableName, bool merged)
        {
            var items = movedItems.ToList();
            return OutputAsync($"주방이동 - {order.OrderNumber}", merged ? "주방 주문서 (합석)" : "주방 주문서 (테이블 이동)",
                () => CreateKitchenTableChangeDocument(order, items, fromTableName, toTableName, merged), quietPreview: true);
        }

        /// <summary>영수증에 찍을 메뉴. 취소한 메뉴는 손님이 내는 금액이 아니므로 뺀다.</summary>
        public static IReadOnlyList<OrderDetailDTO> ReceiptLines(OrderDTO order) =>
            (order.OrderDetails ?? new List<OrderDetailDTO>())
                .Where(d => d.Status != nameof(OrderDetailStatus.Cancelled))
                .OrderBy(d => d.MenuItemName)
                .ToList();

        /// <summary>이번에 보내는 것 말고도 살아 있는 메뉴가 있으면 추가 주문이다(취소한 메뉴는 세지 않는다).</summary>
        public static bool IsAdditionalOrder(OrderDTO order, int sentItemCount) =>
            (order.OrderDetails?.Count(d => d.Status != nameof(OrderDetailStatus.Cancelled)) ?? 0) > sentItemCount;

        /// <summary>
        /// 문서를 만들어 출력 방식대로 내보낸다. FlowDocument와 PrintDialog는 UI 스레드에서만 다룰 수 있다.
        /// 미리보기는 창을 띄우고 바로 돌아오므로 주문·결제 처리를 막지 않는다.
        /// quietPreview면 미리보기 창을 바로 띄우지 않고 "보기" 알림으로 건넨다(주방 주문서).
        /// </summary>
        private Task<bool> OutputAsync(string jobName, string previewTitle, Func<FlowDocument> createDocument, bool quietPreview = false)
        {
            var mode = Mode;
            if (mode == PrintMode.Off || (mode == PrintMode.Preview && _preview == null))
            {
                Log.Information("출력 건너뜀({Mode}) - {Job}", mode, jobName);
                return Task.FromResult(true);
            }

            try
            {
                void Output()
                {
                    var document = createDocument();
                    if (mode != PrintMode.Preview)
                    {
                        PrintToDefaultPrinter(document, jobName);
                    }
                    else if (quietPreview)
                    {
                        _preview!.Offer(previewTitle, document);
                    }
                    else
                    {
                        _preview!.Show(previewTitle, document);
                    }
                }

                // 이미 UI 스레드이거나 WPF 앱이 없으면(테스트) 바로 실행한다.
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher == null || dispatcher.CheckAccess())
                {
                    Output();
                }
                else
                {
                    dispatcher.Invoke(Output);
                }

                Log.Information("출력({Mode}) - {Job}", mode, jobName);
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "출력 실패({Mode}) - {Job}", mode, jobName);
                return Task.FromResult(false);
            }
        }

        private static void PrintToDefaultPrinter(FlowDocument document, string jobName)
        {
            var printDialog = new PrintDialog();

            // 영수증 용지 크기 설정 (80mm x 297mm)
            printDialog.PrintTicket.PageMediaSize = new System.Printing.PageMediaSize(
                80 * 96 / 25.4,  // 80mm를 인치로 변환 후 DPI(96) 적용
                297 * 96 / 25.4); // 297mm를 인치로 변환 후 DPI(96) 적용

            // 다이얼로그 없이 기본 프린터로 바로 출력
            printDialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, jobName);
        }

        private FlowDocument CreateReceiptDocument(OrderDTO order, bool isReprint = false, List<PaymentTransactionDTO>? paymentTransactions = null)
        {
            var document = new FlowDocument
            {
                PageWidth = 280,  // 80mm 영수증 너비에 맞춤
                PageHeight = 600, // 적절한 높이 설정
                PagePadding = new Thickness(10, 10, 10, 10), // 상하좌우 여백 축소
                ColumnWidth = 260, // 열 너비 제한
                FontFamily = new FontFamily("Consolas, 맑은 고딕"),
                FontSize = 10      // 폰트 크기 약간 축소
            };

            AddHeader(document, isReprint);
            AddOrderInfo(document, order, isReprint);
            AddOrderDetails(document, order);
            AddTotalAmount(document, order);
            
            if (paymentTransactions != null && paymentTransactions.Any())
            {
                AddMultiPaymentInfo(document, paymentTransactions);
            }
            else
            {
                AddPaymentInfo(document, order);
            }
            
            AddFooter(document, isReprint);

            return document;
        }

        private void AddHeader(FlowDocument document, bool isReprint = false)
        {
            var header = new Paragraph
            {
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };

            header.Inlines.Add(new Run(SEPARATOR_LINE + "\n"));
            
            if (isReprint)
            {
                header.Inlines.Add(new Run("[ 재출력 ]\n") { FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.Red });
            }
            
            header.Inlines.Add(new Run(string.IsNullOrWhiteSpace(StoreName) ? DefaultStoreName : StoreName.Trim()) { FontSize = 16, FontWeight = FontWeights.Bold });
            if (!string.IsNullOrWhiteSpace(StorePhone))
            {
                header.Inlines.Add(new Run("\nTel: " + StorePhone.Trim()));
            }

            header.Inlines.Add(new Run("\n" + SEPARATOR_LINE));

            document.Blocks.Add(header);
        }

        private void AddOrderInfo(FlowDocument document, OrderDTO order, bool isReprint = false)
        {
            var info = new Paragraph
            {
                Margin = new Thickness(0, 5, 0, 5)
            };

            info.Inlines.Add(new Run($"주문번호: {order.OrderNumber}\n"));
            info.Inlines.Add(new Run($"테이블: {order.TableName}\n"));
            info.Inlines.Add(new Run($"주문일시: {order.OrderDate:yyyy-MM-dd HH:mm:ss}"));
            
            if (isReprint)
            {
                info.Inlines.Add(new Run($"\n재출력시간: {DateTime.Now:yyyy-MM-dd HH:mm:ss}") { Foreground = Brushes.Red });
            }

            document.Blocks.Add(info);
            document.Blocks.Add(new Paragraph(new Run(DASH_LINE)));
        }

        private void AddOrderDetails(FlowDocument document, OrderDTO order)
        {
            var header = new Paragraph
            {
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 5, 0, 5)
            };
            header.Inlines.Add(new Run("[주문내역]"));
            document.Blocks.Add(header);

            var table = new Table
            {
                CellSpacing = 0,
                Margin = new Thickness(0, 5, 0, 5)
            };

            table.Columns.Add(new TableColumn { Width = new GridLength(120) });
            table.Columns.Add(new TableColumn { Width = new GridLength(30) });
            table.Columns.Add(new TableColumn { Width = new GridLength(50) });
            table.Columns.Add(new TableColumn { Width = new GridLength(50) });

            var rowGroup = new TableRowGroup();

            foreach (var detail in ReceiptLines(order))
            {
                var row = new TableRow();

                row.Cells.Add(new TableCell(new Paragraph(new Run(detail.MenuItemName))
                {
                    Margin = new Thickness(0),
                    TextAlignment = TextAlignment.Left
                }));

                row.Cells.Add(new TableCell(new Paragraph(new Run(detail.Quantity.ToString()))
                {
                    Margin = new Thickness(0),
                    TextAlignment = TextAlignment.Center
                }));

                row.Cells.Add(new TableCell(new Paragraph(new Run(detail.UnitPrice.ToString("N0")))
                {
                    Margin = new Thickness(0),
                    TextAlignment = TextAlignment.Right
                }));

                row.Cells.Add(new TableCell(new Paragraph(new Run(detail.SubTotal.ToString("N0")))
                {
                    Margin = new Thickness(0),
                    TextAlignment = TextAlignment.Right
                }));

                rowGroup.Rows.Add(row);
            }

            table.RowGroups.Add(rowGroup);
            document.Blocks.Add(table);
            document.Blocks.Add(new Paragraph(new Run(DASH_LINE)));
        }

        private void AddTotalAmount(FlowDocument document, OrderDTO order)
        {
            var total = new Paragraph
            {
                FontWeight = FontWeights.Bold,
                FontSize = 14,
                Margin = new Thickness(0, 5, 0, 5)
            };

            // 합계는 왼쪽, 금액은 오른쪽 끝에 맞춘다.
            var table = new Table { CellSpacing = 0, Margin = total.Margin, FontWeight = total.FontWeight, FontSize = total.FontSize };
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
            var row = new TableRow();
            row.Cells.Add(new TableCell(new Paragraph(new Run("합계"))));
            row.Cells.Add(new TableCell(new Paragraph(new Run($"{order.TotalAmount:N0}원")) { TextAlignment = TextAlignment.Right }));
            var rows = new TableRowGroup();
            rows.Rows.Add(row);
            table.RowGroups.Add(rows);
            document.Blocks.Add(table);
            document.Blocks.Add(new Paragraph(new Run(DASH_LINE)));
        }

        private void AddPaymentInfo(FlowDocument document, OrderDTO order)
        {
            var payment = new Paragraph
            {
                Margin = new Thickness(0, 5, 0, 5)
            };

            var method = order.PaymentMethod switch
            {
                "Cash" => "현금",
                "Card" => "카드",
                null or "" => "미정",
                var other => other
            };
            payment.Inlines.Add(new Run($"결제방법: {method}\n"));
            if (order.PaymentDate.HasValue)
            {
                payment.Inlines.Add(new Run($"결제일시: {order.PaymentDate.Value:yyyy-MM-dd HH:mm:ss}"));
            }

            document.Blocks.Add(payment);
        }

        private void AddMultiPaymentInfo(FlowDocument document, List<PaymentTransactionDTO> paymentTransactions)
        {
            var payment = new Paragraph
            {
                Margin = new Thickness(0, 5, 0, 5),
                FontWeight = FontWeights.Bold
            };

            payment.Inlines.Add(new Run("결제 내역\n"));
            document.Blocks.Add(payment);

            foreach (var transaction in paymentTransactions.Where(t => t.Status == "Completed"))
            {
                var transInfo = new Paragraph
                {
                    Margin = new Thickness(0, 2, 0, 2)
                };

                var method = transaction.DisplayPaymentMethod;
                var amount = transaction.Amount.ToString("N0");
                var date = transaction.PaymentDate.ToString("MM/dd HH:mm");
                
                transInfo.Inlines.Add(new Run($"{method}: {amount}원 ({date})"));
                document.Blocks.Add(transInfo);
            }

            // 취소된 결제가 있는 경우
            var cancelledTransactions = paymentTransactions.Where(t => t.Status == "Cancelled").ToList();
            if (cancelledTransactions.Any())
            {
                document.Blocks.Add(new Paragraph(new Run("\n취소된 결제"))
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.Red
                });

                foreach (var transaction in cancelledTransactions)
                {
                    var transInfo = new Paragraph
                    {
                        Margin = new Thickness(0, 2, 0, 2),
                        Foreground = Brushes.Red
                    };

                    var method = transaction.DisplayPaymentMethod;
                    var amount = transaction.Amount.ToString("N0");
                    var date = transaction.CancelledDate?.ToString("MM/dd HH:mm") ?? "";
                    
                    transInfo.Inlines.Add(new Run($"{method}: {amount}원 (취소: {date})"));
                    document.Blocks.Add(transInfo);
                }
            }
        }

        private void AddFooter(FlowDocument document, bool isReprint = false)
        {
            var footer = new Paragraph
            {
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };

            footer.Inlines.Add(new Run(SEPARATOR_LINE + "\n"));
            
            if (isReprint)
            {
                footer.Inlines.Add(new Run("[ 재출력 영수증 ]\n") { FontWeight = FontWeights.Bold, Foreground = Brushes.Red });
            }
            
            footer.Inlines.Add(new Run("감사합니다") { FontSize = 14 });
            footer.Inlines.Add(new Run("\n" + SEPARATOR_LINE));

            document.Blocks.Add(footer);
        }

        private static FlowDocument NewKitchenDocument() => new()
        {
            PageWidth = 280,  // 80mm 영수증 너비에 맞춤
            PageHeight = 600, // 적절한 높이 설정
            PagePadding = new Thickness(10, 10, 10, 10),
            ColumnWidth = 260,
            FontFamily = new FontFamily("Consolas, 맑은 고딕"),
            FontSize = 14      // 주방에서 읽기 쉽도록 크게 설정
        };

        private FlowDocument CreateKitchenOrderDocument(OrderDTO order, IEnumerable<OrderDetailDTO> newItems, bool isAddition)
        {
            var document = NewKitchenDocument();

            AddKitchenHeader(document, "[ 주방 주문서 ]", isAddition ? "추가 주문" : null);
            AddKitchenOrderInfo(document, order);
            AddKitchenOrderItems(document, newItems);
            AddKitchenFooter(document);

            return document;
        }

        private FlowDocument CreateKitchenCancelDocument(OrderDTO order, IEnumerable<OrderDetailDTO> cancelledItems, string reason)
        {
            var document = NewKitchenDocument();

            AddKitchenHeader(document, "[ 주문 취소 ]", "아래 메뉴는 만들지 마세요");
            AddKitchenOrderInfo(document, order);
            AddKitchenOrderItems(document, cancelledItems);
            document.Blocks.Add(new Paragraph(new Run($"사유: {reason}")) { FontSize = 13, Margin = new Thickness(0, 6, 0, 0) });
            AddKitchenFooter(document);

            return document;
        }

        private FlowDocument CreateKitchenTableChangeDocument(OrderDTO order, IEnumerable<OrderDetailDTO> movedItems, string fromTableName, string toTableName, bool merged)
        {
            var document = NewKitchenDocument();

            AddKitchenHeader(document, merged ? "[ 합석 ]" : "[ 테이블 이동 ]", "아래 메뉴는 새 테이블로 내 주세요");
            AddKitchenOrderInfo(document, order);
            document.Blocks.Add(new Paragraph(new Run($"{fromTableName} → {toTableName}"))
            {
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 6, 0, 6)
            });
            AddKitchenOrderItems(document, movedItems);
            AddKitchenFooter(document);

            return document;
        }

        private void AddKitchenHeader(FlowDocument document, string title, string? subtitle)
        {
            var header = new Paragraph
            {
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };

            header.Inlines.Add(new Run(SEPARATOR_LINE + "\n") { FontSize = KITCHEN_RULE_FONT_SIZE });
            header.Inlines.Add(new Run(title) { FontSize = 18, FontWeight = FontWeights.Bold });
            if (subtitle != null)
            {
                header.Inlines.Add(new Run("\n" + subtitle) { FontSize = 16, FontWeight = FontWeights.Bold });
            }
            header.Inlines.Add(new Run("\n" + SEPARATOR_LINE) { FontSize = KITCHEN_RULE_FONT_SIZE });

            document.Blocks.Add(header);
        }

        private void AddKitchenOrderInfo(FlowDocument document, OrderDTO order)
        {
            var info = new Paragraph
            {
                Margin = new Thickness(0, 5, 0, 5),
                FontSize = 12
            };

            info.Inlines.Add(new Run($"주문번호: {order.OrderNumber}\n"));
            info.Inlines.Add(new Run($"테이블: {order.TableName}\n"));
            info.Inlines.Add(new Run($"시간: {DateTime.Now:HH:mm:ss}"));

            document.Blocks.Add(info);
            document.Blocks.Add(new Paragraph(new Run(DASH_LINE) { FontSize = KITCHEN_RULE_FONT_SIZE }));
        }

        private void AddKitchenOrderItems(FlowDocument document, IEnumerable<OrderDetailDTO> newItems)
        {
            foreach (var item in newItems.OrderBy(i => i.MenuItemName))
            {
                var itemParagraph = new Paragraph
                {
                    Margin = new Thickness(0, 5, 0, 5),
                    FontSize = 16,  // 메뉴명은 크게
                    FontWeight = FontWeights.Bold
                };

                // 메뉴명과 수량을 한 줄에 표시
                var menuName = item.MenuItemName;
                var quantity = $" x {item.Quantity}";
                
                // 메뉴명 길이 제한 (너무 길면 줄바꿈)
                if (menuName.Length > 20)
                {
                    menuName = menuName.Substring(0, 20) + "...";
                }

                // 왼쪽 정렬된 메뉴명
                itemParagraph.Inlines.Add(new Run(menuName));
                
                // 오른쪽 정렬을 위한 공백 추가
                var totalLength = 25; // 전체 길이
                var spacingLength = totalLength - menuName.Length - quantity.Length;
                if (spacingLength > 0)
                {
                    itemParagraph.Inlines.Add(new Run(new string(' ', spacingLength)));
                }
                
                // 수량
                itemParagraph.Inlines.Add(new Run(quantity) { FontSize = 18 });

                document.Blocks.Add(itemParagraph);
            }
        }

        private void AddKitchenFooter(FlowDocument document)
        {
            var footer = new Paragraph
            {
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 10, 0, 0)
            };

            footer.Inlines.Add(new Run("\n" + SEPARATOR_LINE) { FontSize = KITCHEN_RULE_FONT_SIZE });

            document.Blocks.Add(footer);
        }
    }
}
