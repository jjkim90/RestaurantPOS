# RestaurantPOS

**한국어** · [English](README.en.md)

[![CI](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml/badge.svg)](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml)

테이블 배정부터 주방 전송, 결제와 영수증 발행까지 처리하는 Windows용 WPF 레스토랑 POS입니다.
추가 주문은 새로 담은 메뉴만 주방에 보내고, 결제할 때는 주문 상태와 테이블, 결제 기록을 한 번에 갱신합니다.

[바로 실행](#바로-실행) · [주요 화면](#주요-화면) · [아키텍처](#아키텍처) · [핵심 문제와 해결](#핵심-문제와-해결) · [기술 스택](#기술-스택)

![테이블에서 주문을 받고 주방으로 전송한 뒤 결제하고 영수증을 확인하는 과정](docs/gifs/pos-overview.gif)

## 바로 실행

Windows 10/11과 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)가 있으면 실행할 수 있습니다. 데모에는 SQL Server, 결제 키, 프린터가 필요 없습니다.

```bash
git clone https://github.com/jjkim90/RestaurantPOS.git
cd RestaurantPOS
dotnet run --project RestaurantPOS.WPF
```

- 첫 실행 시 `%LocalAppData%\RestaurantPOS\pos.db`에 SQLite 데이터베이스를 만들고 진행 중인 주문 8건과 최근 나흘의 결제 내역을 채웁니다.
- 기본 카드 결제는 실제 승인 없이 진행됩니다. 영수증과 주방 주문서는 화면에서 미리 볼 수 있습니다. [토스 테스트 결제](#토스-테스트-결제) 시연도 확인할 수 있습니다.
- 처음 상태로 돌아가려면 **설정 → 시스템 설정 → 데모 데이터로 초기화**를 선택하세요.

### 실행 파일로 시작하기

[Releases](https://github.com/jjkim90/RestaurantPOS/releases)에 `RestaurantPOS-win-x64.zip`이 게시되면 압축을 풀고 `RestaurantPOS.WPF.exe`를 실행하세요. ZIP에는 .NET 런타임이 포함됩니다.

## 아키텍처

주문 화면의 **주방 전송**을 예로 들어 MVVM의 명령 전달과 화면 갱신 과정을 보여 줍니다.

![WPF MVVM 구조. View에서 ViewModel을 거쳐 Model로 명령을 전달하고, 처리 결과는 ViewModel의 데이터 바인딩을 통해 화면에 반영됩니다. 아래에는 EF Core 저장 경로와 카드 결제 경로가 있습니다.](docs/images/architecture.png)

- **명령 전달 →** [주문 화면](RestaurantPOS.WPF/Modules/OrderModule/Views/OrderManagementView.xaml)의 버튼은 `ConfirmOrderCommand`에 바인딩됩니다. [ViewModel](RestaurantPOS.WPF/Modules/OrderModule/ViewModels/OrderManagementViewModel.cs)은 새로 담은 메뉴만 모아 `IOrderService.SendToKitchenAsync`를 호출합니다.
- **화면 갱신 ←** [주문 서비스](RestaurantPOS.Services/Services/OrderService.cs)가 `KitchenSendResult`를 반환하면 ViewModel이 새 메뉴 목록을 비우고 저장된 주문을 반영합니다. WPF 데이터 바인딩이 화면의 주문 목록과 합계를 갱신합니다.

카드 결제는 `PaymentViewModel`에서 `ICardPaymentUi`를 통해 요청합니다. 기본 데모는 앱 안에서 승인을 모의합니다. 토스 테스트 모드에서는 WebView2가 결제창을 표시하고 별도의 로컬 서버가 토스 API에 승인·조회·취소를 요청합니다.

| 프로젝트 | 역할 |
|---|---|
| [RestaurantPOS.WPF](RestaurantPOS.WPF/) | Prism 모듈, ViewModel, 대화상자, 알림, WebView2 결제창 |
| [RestaurantPOS.Services](RestaurantPOS.Services/) | 주문·테이블·메뉴·결제 내역 관리, 출력, 엔티티와 DTO 간 매핑 |
| [RestaurantPOS.Data](RestaurantPOS.Data/) | EF Core, Repository와 Unit of Work, 데이터베이스 선택, 데모 데이터 생성 |
| [RestaurantPOS.Core](RestaurantPOS.Core/) | 공통 엔티티, DTO, 열거형, 인터페이스 |
| [RestaurantPOS.PaymentServer](RestaurantPOS.PaymentServer/) | ASP.NET Core 기반 로컬 결제 페이지와 토스 테스트 API 연동 |
| [RestaurantPOS.Tests](RestaurantPOS.Tests/) | 서비스, 데이터 저장 규칙, ViewModel, 승인 서버 검증 |

## 핵심 문제와 해결

### 추가 주문을 주방에 중복 전송하지 않으려면

주방으로 보낸 메뉴와 새로 담은 메뉴를 분리합니다. 메뉴 추가, 테이블 점유, 메뉴 확정을 함께 저장한 뒤 이번에 확정한 항목만 출력합니다. 출력이 실패하면 주문은 유지하고 같은 주문서를 다시 출력할 수 있습니다.

### 카드 승인 후 로컬 저장이 실패하면

결제 기록 생성, 주문 완료, 테이블 비우기를 한 트랜잭션으로 묶습니다. 외부 카드 승인은 로컬 트랜잭션으로 되돌릴 수 없으므로 토스에 승인을 요청하기 전에 결제 시도를 먼저 저장합니다. 로컬 저장에 실패하면 다음에 결제 화면을 열 때 기존 승인 결과를 조회하고, 확인이 끝날 때까지 새 결제를 차단합니다.

### 일부 메뉴를 취소하거나 테이블을 합치면

일부 수량을 취소할 때는 남은 수량과 취소한 수량을 별도 행으로 나누고 취소 사유를 기록합니다. 주문 정정과 테이블 이동·합석은 각각 한 트랜잭션으로 처리합니다. 테이블 카드, 영수증, 결제 내역에는 취소한 메뉴를 제외한 금액을 표시합니다.

### 결제 내역을 나눠 불러와도 합계를 맞추려면

목록은 50건씩 불러오고 건수와 합계는 데이터베이스에서 검색 조건에 맞는 전체 거래를 집계합니다. 조회와 표시에 모두 결제 시각을 사용하고, 기본 영업일 마감 시각은 오전 5시로 둡니다.

## 기술 스택

- **데스크톱** — C#, .NET 10, WPF, WPF-UI 4.3, Prism 8 (DryIoc), Pretendard
- **데이터** — Entity Framework Core 10, SQLite(기본), SQL Server(선택), Mapperly
- **카드 결제** — WebView2, ASP.NET Core Minimal APIs, Toss Payments 테스트 환경
- **로그와 품질 관리** — Serilog, xUnit, GitHub Actions

## 주요 화면

[주문과 결제](#주문과-결제) · [주문 정정과 재결제](#주문-정정과-재결제) · [매장 관리](#매장-관리) · [토스 테스트 결제](#토스-테스트-결제) · [작은 화면과 다크 테마](#작은-화면과-다크-테마)

### 주문과 결제

#### 테이블 맵

상단에는 매장 전체의 사용 중인 테이블 수, 진행 중인 주문 수, 오늘 매출이 표시됩니다. 기본값으로 테이블 사용 시간이 30분을 넘으면 주황색, 60분을 넘으면 빨간색으로 표시됩니다. 마지막 추가 주문 이후 경과 시간은 따로 표시됩니다.

![테이블 맵](docs/images/table-management-overview.png)

#### 주문

주방에 보낸 메뉴와 새로 담은 메뉴를 구분합니다. 메뉴 타일에서 담은 수량을 확인하고, 타일을 길게 눌러 품절로 바꿀 수 있습니다.

![주문](docs/images/order-management-overview.png)

#### 추가 주문서

추가 주문서는 이번에 담은 메뉴만 표시합니다. 전송 알림에서 **보기**를 누르면 주문서를 확인할 수 있습니다.

![추가 주문서](docs/images/kitchen-ticket-preview.png)

#### 현금 결제

키패드나 빠른 금액 버튼으로 받은 금액을 입력하면 거스름돈을 바로 계산합니다.

![현금 결제](docs/images/payment-dialog.png)

#### 영수증 미리보기

결제가 끝나면 취소한 메뉴를 제외한 영수증이 열립니다.

![영수증 미리보기](docs/images/receipt-preview.png)

#### 결제 내역

영업일과 결제 수단으로 필터링하거나 주문번호, 테이블, 금액으로 검색합니다. 건수와 합계는 검색 조건에 맞는 전체 결제 내역을 기준으로 계산합니다.

![결제 내역](docs/images/payment-history-overview.png)

#### 포장·배달·대기

진행 중인 주문만 표시합니다. 새 주문을 만들면 앱이 빈자리를 자동으로 배정합니다.

![포장·배달·대기](docs/images/system-tables-overview.png)

[↑ 주요 화면](#주요-화면)

### 주문 정정과 재결제

#### 주방에 보낸 메뉴 취소

취소할 수량과 사유를 선택하면 해당 금액이 주문 합계에서 빠지고 주방에 취소 주문서가 전달됩니다.

![주방에 보낸 메뉴 취소](docs/images/order-cancel-dialog.png)

#### 이동할 테이블 선택

주문 패널의 **더보기**에서 빈 테이블로 주문을 옮기거나 사용 중인 테이블과 합칩니다. 주문 전체도 여기서 취소할 수 있습니다.

![이동할 테이블 선택](docs/images/table-move-picker.png)

#### 테이블 이동과 합석

1번 테이블의 주문을 빈 2번 테이블로 옮긴 뒤 3번 테이블의 주문과 합칩니다. 합산 금액은 3번 테이블에 표시됩니다.

![테이블 이동과 합석](docs/gifs/table-move-merge.gif)

#### 결제 취소와 재결제

카드 결제를 취소한 뒤 같은 주문을 다시 결제합니다. 결제 내역에 취소한 거래와 새 거래가 모두 남습니다.

![결제 취소와 재결제](docs/gifs/payment-cancel-repay.gif)

[↑ 주요 화면](#주요-화면)

### 매장 관리

#### 메뉴 관리

카테고리와 메뉴를 편집하고 목록에서 바로 품절 여부를 바꿉니다.

![메뉴 관리](docs/images/menu-settings-overview.png)

#### 메뉴 추가·수정·삭제

메뉴를 추가하고 가격을 수정한 뒤 품절로 바꾸고 삭제합니다. 카테고리별 메뉴 수도 함께 바뀝니다.

![메뉴 추가·수정·삭제](docs/gifs/menu-crud.gif)

#### 홀과 테이블 편집

홀과 테이블을 추가하고 이름을 바꾸거나 삭제합니다. 새 홀은 테이블 맵에 바로 나타납니다.

![홀과 테이블 편집](docs/gifs/table-crud.gif)

#### 매장 환경

테마, 출력 방식, 매장 정보, 영업일 마감 시각, 테이블 경과 시간 알림 기준을 바꿀 수 있습니다.

![매장 환경](docs/images/system-settings.png)

[↑ 주요 화면](#주요-화면)

### 토스 테스트 결제

#### 카드 결제 시연

토스페이먼츠 테스트 환경에서 카드사 앱 인증부터 승인까지 진행한 녹화입니다. 실제 출금은 없습니다. 영상은 2배속이며 인증 대기 구간은 더 빠르게 재생됩니다.

![카드 결제 시연](docs/gifs/toss-test-payment.gif)

#### 결제창

로컬 승인 서버가 제공하는 결제 페이지를 WebView2로 엽니다. 주문명과 금액을 확인하고 결제를 시작합니다.

![결제창](docs/images/toss-payment-window.png)

#### 카드사 앱 인증

카드사를 선택하면 결제창 안에 해당 카드사의 인증 안내가 나타납니다.

![카드사 앱 인증](docs/images/toss-payment-appcard.png)

#### 승인 후 영수증

로컬 서버가 토스에 승인을 요청합니다. 승인이 끝나면 결제창이 닫히고 영수증이 열리며 테이블이 비워집니다.

![승인 후 영수증](docs/images/toss-payment-receipt.png)

#### 토스 결제 내역

승인된 거래는 카드 결제로 기록됩니다. 여기서 결제를 취소하면 로컬 서버가 토스에도 취소를 요청합니다.

![토스 결제 내역](docs/images/toss-payment-history.png)

[↑ 주요 화면](#주요-화면)

### 작은 화면과 다크 테마

#### 1024×768 주문 화면

창이 좁거나 낮으면 메뉴 타일과 주문 카드의 간격이 줄어 15인치 POS에서도 더 많은 항목을 한눈에 볼 수 있습니다.

![1024×768 주문 화면](docs/images/small-screen-order.png)

#### 다크 테마 · 테이블 맵

![다크 테마 · 테이블 맵](docs/images/table-management-dark.png)

#### 다크 테마 · 주문

![다크 테마 · 주문](docs/images/order-management-dark.png)

#### 다크 테마 · 결제 내역

![다크 테마 · 결제 내역](docs/images/payment-history-dark.png)

[↑ 주요 화면](#주요-화면) · [맨 위로](#restaurantpos)
