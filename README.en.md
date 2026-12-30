# RestaurantPOS

[한국어](README.md) · **English**

[![CI](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml/badge.svg)](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml)

RestaurantPOS is a WPF point-of-sale app for Windows. Staff can seat guests, send orders to the kitchen, take payments and issue receipts.
Each new kitchen ticket includes only the items added in that round. At checkout, the app records the payment, closes the order and frees the table in one transaction.

[Quick start](#quick-start) · [Screenshots](#screenshots) · [Architecture](#architecture) · [Engineering decisions](#engineering-decisions) · [Tech stack](#tech-stack)

![Taking a table order, sending it to the kitchen, accepting payment and viewing the receipt](docs/gifs/pos-overview.gif)

## Quick start

Run the demo on Windows 10 or 11 with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). You can try it without SQL Server, payment credentials or a printer. The app interface is in Korean.

```bash
git clone https://github.com/jjkim90/RestaurantPOS.git
cd RestaurantPOS
dotnet run --project RestaurantPOS.WPF
```

- On first launch, the app creates a SQLite database at `%LocalAppData%\RestaurantPOS\pos.db` with eight open orders and four days of payment history.
- The demo simulates card payments and previews receipts and kitchen tickets on screen. See the [Toss Payments sandbox](#toss-payments-sandbox) for a recording of the optional checkout flow.
- To restore the sample data, choose **설정 → 시스템 설정 → 데모 데이터로 초기화** (Settings → System settings → Reset demo data).

### Run a packaged build

When `RestaurantPOS-win-x64.zip` is available on the [Releases page](https://github.com/jjkim90/RestaurantPOS/releases), extract it and run `RestaurantPOS.WPF.exe`. The package includes the .NET runtime.

## Architecture

The **Send to kitchen** action illustrates how a command travels through the MVVM layers and how the order screen updates in response.

![WPF MVVM architecture. Commands travel from the view through the view model to the model. Results flow back through the view model and data binding. The lower rows show EF Core persistence and card payments.](docs/images/architecture.png)

- **Command →** The button in the [order view](RestaurantPOS.WPF/Modules/OrderModule/Views/OrderManagementView.xaml) binds to `ConfirmOrderCommand`. The [view model](RestaurantPOS.WPF/Modules/OrderModule/ViewModels/OrderManagementViewModel.cs) passes only newly added items to `IOrderService.SendToKitchenAsync`.
- **UI update ←** When the [order service](RestaurantPOS.Services/Services/OrderService.cs) returns a `KitchenSendResult`, the view model clears the new items and applies the saved order. WPF data binding refreshes the item list and total.

`PaymentViewModel` requests card payments through `ICardPaymentUi`. The demo simulates approval inside the app. In sandbox mode, WebView2 displays the checkout page and a separate local server calls the Toss Payments API to confirm, look up and cancel payments.

| Project | Responsibility |
|---|---|
| [RestaurantPOS.WPF](RestaurantPOS.WPF/) | Prism modules, view models, dialogs, notifications and WebView2 checkout |
| [RestaurantPOS.Services](RestaurantPOS.Services/) | Orders, tables, menus, payment history, printing and entity-to-DTO mapping |
| [RestaurantPOS.Data](RestaurantPOS.Data/) | EF Core, repositories, unit of work, database selection and demo data |
| [RestaurantPOS.Core](RestaurantPOS.Core/) | Shared entities, DTOs, enums and interfaces |
| [RestaurantPOS.PaymentServer](RestaurantPOS.PaymentServer/) | Local ASP.NET Core checkout page and integration with the Toss Payments sandbox |
| [RestaurantPOS.Tests](RestaurantPOS.Tests/) | Coverage for services, persistence rules, view models and the payment server |

## Engineering decisions

### Keeping duplicate items off kitchen tickets

The app tracks new items separately from items already sent to the kitchen. It saves the items, table occupancy and order confirmation together, then prints only the items confirmed in this round. If printing fails, staff can reprint the ticket without submitting the order again.

### Recovering from a failed save after card approval

The app records the payment, closes the order and frees the table in one database transaction. A local rollback cannot undo an external card approval, so the app saves the payment attempt before requesting confirmation from Toss Payments. If the final save fails, reopening checkout retrieves the existing payment status. The app blocks a second charge until it resolves the first attempt.

### Keeping totals consistent after an order changes

For a partial cancellation, the app splits the item into two rows and records the reason on the canceled row. Each order correction, table move or merge runs in one transaction. Table cards, receipts and payment history all exclude canceled items from the total.

### Showing accurate totals across pages

Payment history loads 50 rows at a time. The database counts and sums all matching transactions, and the list displays the same payment timestamps used for filtering. The default business day ends at 5 a.m.

## Tech stack

- **Desktop** — C#, .NET 10, WPF, WPF-UI 4.3, Prism 8 (DryIoc), Pretendard
- **Data** — Entity Framework Core 10, SQLite by default, optional SQL Server, Mapperly
- **Card payments** — WebView2, ASP.NET Core Minimal APIs, Toss Payments sandbox
- **Logging and quality** — Serilog, xUnit, GitHub Actions

## Screenshots

[Orders and payments](#orders-and-payments) · [Order changes and refunds](#order-changes-and-refunds) · [Store management](#store-management) · [Toss Payments sandbox](#toss-payments-sandbox) · [Compact layout and dark theme](#compact-layout-and-dark-theme)

### Orders and payments

#### Floor plan

The header shows occupied tables, open orders and sales for the day. Each section shows its own occupancy. By default, the table timer turns orange after 30 minutes of occupancy and red after 60. A separate timer shows how long it has been since the last round of items went to the kitchen.

![Floor plan](docs/images/table-management-overview.png)

#### Order entry

The order panel separates items already sent to the kitchen from new items. Each menu tile shows the quantity in the current round. Press and hold a tile to mark it as sold out.

![Order entry](docs/images/order-management-overview.png)

#### Kitchen ticket for a second round

The kitchen ticket lists only the items added in this round. Select **보기** (View) in the notification to preview the ticket.

![Kitchen ticket for a second round](docs/images/kitchen-ticket-preview.png)

#### Cash payment

Enter the amount received with the keypad or a preset button to see the change due.

![Cash payment](docs/images/payment-dialog.png)

#### Receipt preview

After checkout, the receipt opens automatically and lists only the items the customer paid for.

![Receipt preview](docs/images/receipt-preview.png)

#### Payment history

Filter by business day and payment method, or search by order number, table or amount. Counts and totals cover all matching transactions across every page.

![Payment history](docs/images/payment-history-overview.png)

#### Pickup, delivery and waiting orders

Only active orders appear here. The app assigns an available slot when you create an order.

![Pickup, delivery and waiting orders](docs/images/system-tables-overview.png)

[↑ Screenshots](#screenshots)

### Order changes and refunds

#### Cancel items sent to the kitchen

Choose a quantity and a reason. The app deducts the amount from the order total and sends a cancellation ticket to the kitchen.

![Cancel items sent to the kitchen](docs/images/order-cancel-dialog.png)

#### Select a destination table

Open **더보기** (More) to move an order to an empty table, merge it with another table’s order or cancel the entire order.

![Select a destination table](docs/images/table-move-picker.png)

#### Move and merge tables

The demo moves an order from table 1 to empty table 2, then merges it with the order at table 3. Table 3 shows the combined total.

![Move and merge tables](docs/gifs/table-move-merge.gif)

#### Refund and take payment again

The cashier refunds a card payment and takes a new payment for the same order. Both transactions remain in the payment history.

![Refund and take payment again](docs/gifs/payment-cancel-repay.gif)

[↑ Screenshots](#screenshots)

### Store management

#### Menu management

Edit categories and menu items, or toggle availability directly in the list.

![Menu management](docs/images/menu-settings-overview.png)

#### Edit menu items

The demo adds an item, changes its price, marks it as sold out and deletes it. The category count updates with the menu.

![Edit menu items](docs/gifs/menu-crud.gif)

#### Edit dining areas and tables

Add, rename and delete dining areas and tables. New areas appear on the floor plan immediately.

![Edit dining areas and tables](docs/gifs/table-crud.gif)

#### Store preferences

Choose a theme and print mode, edit store details, and set the business day cutoff and table timers.

![Store preferences](docs/images/system-settings.png)

[↑ Screenshots](#screenshots)

### Toss Payments sandbox

#### Card checkout demo

This recording shows card issuer authentication and approval in the Toss Payments sandbox. No money changes hands. The video runs at double speed, with longer waits sped up further.

![Card checkout demo](docs/gifs/toss-test-payment.gif)

#### Checkout window

WebView2 opens the checkout page served by the local payment server. The customer can check the order name and amount before paying.

![Checkout window](docs/images/toss-payment-window.png)

#### Card issuer authentication

After the customer chooses a card issuer, the checkout window displays the issuer’s authentication instructions.

![Card issuer authentication](docs/images/toss-payment-appcard.png)

#### Receipt after approval

The local server requests confirmation from Toss Payments. Once payment succeeds, the checkout window closes, the receipt opens and the table becomes available.

![Receipt after approval](docs/images/toss-payment-receipt.png)

#### Sandbox payment history

The approved transaction appears as a card payment. Refunding it here also sends a cancellation request to Toss Payments through the local server.

![Sandbox payment history](docs/images/toss-payment-history.png)

[↑ Screenshots](#screenshots)

### Compact layout and dark theme

#### Order entry at 1024×768

On smaller displays, the app reduces spacing between tiles and cards so more items fit on a 15-inch terminal.

![Order entry at 1024×768](docs/images/small-screen-order.png)

#### Dark theme · Floor plan

![Dark theme · Floor plan](docs/images/table-management-dark.png)

#### Dark theme · Order entry

![Dark theme · Order entry](docs/images/order-management-dark.png)

#### Dark theme · Payment history

![Dark theme · Payment history](docs/images/payment-history-dark.png)

[↑ Screenshots](#screenshots) · [Back to top](#restaurantpos)
