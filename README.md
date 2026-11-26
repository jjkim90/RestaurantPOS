# RestaurantPOS

[![CI](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml/badge.svg)](https://github.com/jjkim90/RestaurantPOS/actions/workflows/ci.yml)

테이블, 주문, 결제 상태를 분리해 관리하는 WPF 레스토랑 POS입니다.
추가 주문 시 새로 담은 메뉴만 주방으로 보내고, 결제가 끝나면 주문·테이블·결제 기록을 한 번에 갱신합니다.
주방으로 보낸 뒤에도 메뉴 취소·주문 취소·테이블 이동·합석으로 바로잡을 수 있고, 15인치 POS 화면(1024×768)에서도 한눈에 보입니다.
설치할 것 없이 `dotnet run` 한 줄로 영업 중인 매장 데모가 열립니다.

![주문부터 영수증까지](docs/gifs/pos-overview.gif)

## 바로 실행

Windows 10/11과 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)만 있으면 됩니다. SQL Server, 결제 키, 프린터는 필요 없습니다.

```bash
git clone https://github.com/jjkim90/RestaurantPOS.git
cd RestaurantPOS
dotnet run --project RestaurantPOS.WPF
```

- 첫 실행 때 `%LocalAppData%\RestaurantPOS\pos.db`(SQLite)를 만들고, 진행 중인 주문 8건과 최근 나흘의 결제 내역이 있는 데모 데이터를 채웁니다.
- 카드 결제는 실제 승인 없이 진행되는 **데모 결제**로, 영수증과 주방 주문서는 **화면 미리보기**로 나옵니다(주방 주문서는 알림의 '보기'를 누르면 열립니다). 토스 테스트 결제창을 띄우려면 [토스 테스트 결제](#토스-테스트-결제-선택)를 참고하세요.
- 설정 › 시스템 설정의 **데모 데이터로 초기화**를 누르면 언제든 처음 상태로 돌아갑니다.

### 실행 파일로 받기

[Releases](https://github.com/jjkim90/RestaurantPOS/releases)에서 `RestaurantPOS-win-x64.zip`을 받아 압축을 풀고 `RestaurantPOS.WPF.exe`를 실행합니다. .NET 런타임이 포함된 단일 실행 파일이라 따로 설치할 것이 없습니다.

## 주요 화면

| 테이블 맵 | 주문 |
|---|---|
| ![테이블 맵](docs/images/table-management-overview.png) | ![주문](docs/images/order-management-overview.png) |
| 경과 시간이 기준(기본 30분·60분, 설정에서 변경)을 넘으면 주황·빨강으로 표시합니다. 구역 칩에는 그 구역의 사용 수를, 상단에는 매장 전체의 사용중 테이블·진행 중 주문·오늘 매출을 보여 줍니다. | 주방에 보낸 메뉴와 새로 담은 메뉴를 나눠 보여 줍니다. 타일의 수량 배지와 '주방 전송 (3)' 버튼으로 무엇이 몇 개 나가는지 알 수 있고, 타일을 길게 누르면 품절로 바꿉니다. |

| 추가 주문의 주방 주문서 | 현금 결제 |
|---|---|
| ![주방 주문서](docs/images/kitchen-ticket-preview.png) | ![현금 결제](docs/images/payment-dialog.png) |
| 이미 보낸 메뉴가 있으면 "추가 주문"으로 표시하고 이번에 담은 메뉴만 찍습니다. 전송할 때마다 창이 뜨지 않고, 알림의 '보기'를 눌렀을 때만 열립니다. | 키패드와 빠른 금액(천 원~5만 원)으로 받은 금액을 넣으면 거스름돈을 바로 계산합니다. |

| 결제 내역 | 메뉴 관리 |
|---|---|
| ![결제 내역](docs/images/payment-history-overview.png) | ![메뉴 관리](docs/images/menu-settings-overview.png) |
| 영업일 기준 기간·결제 수단 필터, 주문번호·테이블·금액 검색, 결제 취소와 재결제, 결제 전 취소 주문, 동기화 실패 건 재시도를 한 화면에서 다룹니다. 건수와 합계는 조회 조건 전체로 계산합니다. | 카테고리와 메뉴를 앱 안의 폼으로 편집하고, 목록의 스위치로 바로 품절로 바꿉니다. |

| 포장·배달·대기 | 영수증 미리보기 | 시스템 설정 |
|---|---|---|
| ![포장·배달·대기](docs/images/system-tables-overview.png) | ![영수증](docs/images/receipt-preview.png) | ![시스템 설정](docs/images/system-settings.png) |
| 진행 중인 포장·배달·대기 주문만 보여 주고, '새 포장 주문'을 누르면 자리가 자동으로 정해집니다. | 결제가 끝나면 영수증을 화면에 띄웁니다. 취소한 메뉴는 찍히지 않습니다. | 테마, 출력 방식, 매장 정보, 영업일 마감 시각, 경과 시간 알림 기준, 데모 데이터 초기화를 다룹니다. |

### 영업 중 바로잡기와 작은 화면

| 보낸 메뉴 취소 | 테이블 이동·합석 | 1024×768 화면 |
|---|---|---|
| ![메뉴 취소](docs/images/order-cancel-dialog.png) | ![테이블 이동](docs/images/table-move-picker.png) | ![작은 화면](docs/images/small-screen-order.png) |
| 주방으로 보낸 메뉴를 누르면 수량과 사유를 골라 취소합니다. 금액에서 빠지고 주방에는 취소 주문서가 갑니다. | 주문 패널의 '더보기'에서 빈 테이블로 옮기거나 사용 중인 테이블과 합칩니다. 주문 전체 취소도 여기서 합니다. | 창이 좁거나 낮으면 타일과 카드가 자동으로 촘촘해져, 15인치 POS에서도 메뉴와 테이블이 스크롤 없이 보입니다. |

| 테이블 이동과 합석 | 결제 취소와 재결제 |
|---|---|
| ![테이블 이동과 합석](docs/gifs/table-move-merge.gif) | ![결제 취소와 재결제](docs/gifs/payment-cancel-repay.gif) |
| 테이블1 주문을 빈 테이블2로 옮긴 뒤 사용 중인 테이블3과 합칩니다. 금액은 테이블3으로 모이고 옮겨 간 자리는 비워집니다. | 결제 내역에서 카드 결제를 취소하고 같은 주문을 다시 결제합니다. 취소된 결제와 새 결제가 결제 기록에 함께 남습니다. |

### 메뉴·테이블 편집

| 메뉴 추가·수정·품절·삭제 | 홀·테이블 추가·수정·삭제 |
|---|---|
| ![메뉴 편집](docs/gifs/menu-crud.gif) | ![테이블 편집](docs/gifs/table-crud.gif) |
| 설정 › 메뉴 관리에서 메뉴를 추가하고, 가격을 고치고, 품절로 바꾼 뒤 삭제합니다. 카테고리의 메뉴 개수도 함께 바뀝니다. | 설정 › 테이블/홀 관리에서 홀과 테이블을 추가하고, 이름을 바꾸고, 삭제합니다. 새 홀은 테이블 맵에 칩으로 바로 나타납니다. |

### 토스 테스트 결제

본인 카드로 토스페이먼츠 **테스트 환경**에서 결제한 화면 녹화입니다. 앱카드 인증까지 실제로 진행했고, 승인돼도 실제 출금은 없습니다. 2배속으로 재생했고, 카드사 목록을 둘러본 구간과 앱카드 인증을 기다린 구간은 더 빠르게 돌렸습니다. 켜는 방법은 [토스 테스트 결제 (선택)](#토스-테스트-결제-선택)에 있습니다.

![토스 테스트 결제](docs/gifs/toss-test-payment.gif)

| 결제창 | 앱카드 인증 |
|---|---|
| ![토스 결제창](docs/images/toss-payment-window.png) | ![앱카드 인증](docs/images/toss-payment-appcard.png) |
| 로컬 승인 서버가 준 페이지에서 토스 결제창이 열립니다. 주문명과 금액이 주문과 같고, 결제 다이얼로그에는 "토스 테스트 결제 · 실제 출금 없음"이 표시됩니다. | 카드사를 고르면 토스 결제창 안에서 카드사 인증이 이어집니다. 별도 창 없이 WebView2 결제창 안에서 끝납니다. |

| 승인 후 영수증 | 결제 내역 |
|---|---|
| ![승인 후 영수증](docs/images/toss-payment-receipt.png) | ![토스 결제 내역](docs/images/toss-payment-history.png) |
| 결제창 결과를 승인 서버가 토스에 승인 요청하고, 승인되면 창이 닫히며 영수증이 나오고 테이블이 비워집니다. | 카드 결제로 기록됩니다. 여기서 취소하면 승인 서버를 거쳐 토스 결제도 취소됩니다. |

다크 테마도 지원합니다.

| 테이블 맵 | 주문 | 결제 내역 |
|---|---|---|
| ![다크 테이블 맵](docs/images/table-management-dark.png) | ![다크 주문](docs/images/order-management-dark.png) | ![다크 결제 내역](docs/images/payment-history-dark.png) |

## 핵심 문제와 해결

- **추가 주문이 주방에 중복으로 가는 문제**
  기존 주문과 새 주문을 같은 목록으로 다루면 추가 주문 때 이미 만든 메뉴까지 다시 출력됩니다.
  메뉴 추가와 테이블 점유, 메뉴 확정을 함께 저장합니다. 저장을 마치면 이번에 전송한 메뉴만 출력합니다. 저장 실패 후 재전송했을 때의 수량도 테스트합니다.

- **결제 상태가 어긋나는 문제**
  결제 기록 생성, 주문 완료, 테이블 비우기 중 일부만 저장되면 운영 상태가 꼬입니다.
  세 변경을 한 트랜잭션으로 묶습니다. 토스 카드 승인을 요청하기 전에 결제 시도를 저장합니다. 승인 후 로컬 저장이 실패하면 같은 주문의 결제 또는 재결제 화면을 다시 열어 기존 승인 결과를 조회할 수 있습니다. 결과를 확인하는 동안에는 해당 주문의 새 결제를 차단합니다.
  카드 환불은 원거래에 저장된 제공자를 따릅니다. 기존 카드 거래는 `demo_` 키 접두사로 데모 거래를 식별하며, 토스 거래의 환불은 원래 결제 키로 토스 모드의 로컬 승인 서버를 거칩니다(데모 모드에서는 막힘).

- **주방으로 보낸 뒤에는 고칠 수 없던 문제**
  손님이 메뉴를 취소하거나 다른 테이블에 잘못 입력하면 틀린 금액 그대로 결제할 수밖에 없었습니다.
  메뉴 취소(일부 수량은 남은 행과 사유가 적힌 취소 행으로 분할), 주문 전체 취소, 테이블 이동, 합석을 서비스의 한 트랜잭션으로 만들고, 합계·테이블 카드·영수증·결제 내역이 모두 "취소 제외" 한 함수의 값을 쓰게 했습니다.

- **화면의 숫자가 경고 없이 틀릴 수 있던 문제**
  결제 내역이 200건만 불러와 그 행으로 건수와 합계를 계산했고, 기간은 결제 시각으로 거르면서 주문 시각을 보여 줬고, '오늘'은 자정에 끊겼습니다.
  건수와 합계는 조회 조건 전체를 DB에서 집계하고, 목록은 50건씩 이어 불러오고, 시각은 결제 시각으로 통일하고, 영업일 마감 시각(기본 05:00)을 설정으로 뒀습니다.

- **화면과 데이터 접근이 엉키는 문제**
  화면은 ViewModel, 상태 변경은 Service, 저장은 Repository·Unit of Work로 나눴습니다.
  ViewModel은 다이얼로그 뷰를 직접 만들지 않고 뷰모델만 넘겨서, 대화상자·토스트 대역으로 테스트할 수 있습니다.

## 이번 개선 (2026-11)

| 영역 | 이전 | 이후 |
|---|---|---|
| UI | DevExpress 평가판(재배포 불가), Win32 메시지 박스 | WPF-UI 4.3과 자체 디자인 토큰, 앱 안 다이얼로그·토스트, 라이트·다크 |
| 런타임 | .NET 8(2026-11 지원 종료) | .NET 10 LTS, EF Core 10 |
| 데이터 | SQL Server 필수, 마이그레이션·스크립트 혼재 | SQLite 기본(SQL Server 선택), 시작 시 기존 DB 스키마 갱신 및 신규 매장 시드 |
| 매핑 | AutoMapper 15(취약점, 상용 라이선스) | Mapperly 소스 생성기 |
| 결제·출력 | 결제 키·프린터 없으면 시연 불가 | 데모 결제, 영수증·주방 주문서 미리보기 |
| 품질 | 테스트 프로젝트 없음, 빌드 경고 100여 건 | xUnit 테스트 40개, 경고 0, GitHub Actions CI |

### UX 개선 (2026-11)

| 영역 | 이전 | 이후 |
|---|---|---|
| 주문 정정 | 주방으로 보낸 메뉴는 수정·취소 불가 | 메뉴 취소(사유 필수), 주문 취소, 테이블 이동, 합석, 주방 취소·이동 주문서 |
| 결제 내역 | 200건에서 잘린 건수·합계, 주문 시각 표시, 자정 기준 '오늘' | 조건 전체 집계와 '더 보기', 결제 시각 표시, 영업일 마감 시각, 검색, 결제 전 취소 주문 표시 |
| 주문 화면 | 조회 실패가 화면에 안 보임, 타일에 담긴 수량 없음, 품절 전환은 설정에서만 | 실패 화면과 다시 시도, 수량 배지, 타일을 길게 눌러 품절 전환, '주방 전송 (n)' |
| 주방 출력 | 출력에 실패해도 "보냈습니다" 알림 | 실패를 알리고 같은 메뉴로 다시 출력, 미리보기는 알림의 '보기'로 |
| 작은 화면 | 1024×768에서 메뉴 6개·테이블 6개만 보이고 결제창이 잘림 | 메뉴 16개·테이블 12개까지 한 화면, 결제창이 최소 창(1024×680)에도 들어감 |
| 테이블 맵 | 요약의 기준이 탭마다 다르고 단위가 섞임, 경과 시간 기준 고정 | 매장 전체 요약과 구역 칩, "김치찌개 외 2종 · 5개", 경과 시간 기준 설정, 추가 주문 뒤 경과 |
| 포장·배달·대기 | 종류마다 5칸 고정 | 진행 중인 주문만 보여 주고 자리는 자동 발급 |

개선 중 찾아 고친 기존 결함:

- 저장에 실패해 되돌린 변경이 같은 컨텍스트의 다음 저장에 섞여 들어가던 문제(실패한 결제 기록이 나중에 저장됨)
- 주문 화면의 조회가 실패하면 직전에 연 테이블의 주문이 새 테이블 이름 아래 남고, 그대로 전송하면 이전 테이블 주문에 붙던 문제
- 주방 주문서 출력에 실패해도 성공으로 알리던 문제
- 포장·배달 주문 화면에서 돌아오면 포장 탭이 아니라 첫 홀이 열리던 문제

- 결제를 모두 취소해도 주문이 '완료'로 남던 문제
- 판매 중지·비표시로 새로 만든 메뉴·카테고리가 DB 기본값 때문에 판매 중·표시로 저장되던 문제
- 메뉴 관리에서 품절 메뉴가 사라져 다시 판매로 돌릴 수 없던 문제
- 주문 화면에서 기존 주문이 가끔 비어 보이던 DbContext 동시 사용 문제

## 기술 스택

- **C# / .NET 10 / WPF** — 데스크톱 POS
- **WPF-UI 4.3** — Fluent 스타일 창과 기본 컨트롤. 색·간격·글꼴은 `Themes/`의 자체 토큰으로 관리
- **Prism 8 (DryIoc)** — 모듈과 영역 내비게이션, DI
- **Entity Framework Core 10 + SQLite / SQL Server** — 프로바이더는 설정으로 선택. SQLite에서는 금액을 정수(원)로 저장해 정렬·합계를 DB에서 처리
- **Repository + Unit of Work** — 여러 상태 변경을 한 저장 경계로 묶음
- **Mapperly** — 컴파일 시점에 생성되는 엔티티↔DTO 매핑
- **TossPayments + WebView2 + ASP.NET Core** — 기본은 데모 결제. 토스 모드에서는 로컬 승인 서버(최소 API)가 시크릿 키로 승인을 대행하고, 앱은 WebView2로 테스트 결제창만 띄움
- **Serilog** — 파일 로그
- **xUnit** — SQLite 인메모리 DB로 서비스·ViewModel 테스트
- **Pretendard** — 한글 UI 글꼴(SIL OFL 1.1, `RestaurantPOS.WPF/Resources/Fonts`)

## 아키텍처

```text
View ─ ViewModel ─ Service ─ UnitOfWork/Repository ─ DbContext ─ SQLite | SQL Server
              └─ IAppDialogService · IToastService · IPrintService · ICardPaymentUi

토스 모드: ICardPaymentUi ─ WebView2 결제창 ─ 로컬 승인 서버(localhost, 시크릿 키) ─ 토스 API
```

| 프로젝트 | 역할 |
|---|---|
| `RestaurantPOS.Core` | 엔티티, DTO, Enum, 인터페이스 |
| `RestaurantPOS.Data` | `DbContext`와 EF 설정, 프로바이더 선택, 저장 시각 인터셉터, Repository·Unit of Work, 데모 시드 |
| `RestaurantPOS.Services` | 주문·결제·결제 내역·메뉴·출력 로직, 매핑 |
| `RestaurantPOS.WPF` | Prism 모듈(테이블·주문·결제 내역·메뉴·설정), 셸, 다이얼로그·토스트, 테마 |
| `RestaurantPOS.PaymentServer` | 토스 테스트 결제용 로컬 승인 서버(ASP.NET Core 최소 API). 결제 페이지 제공, 승인·조회·취소 대행. 키는 User Secrets |
| `RestaurantPOS.Tests` | 서비스·저장 규칙·ViewModel·승인 서버 테스트 |

## 설정

설정 파일 없이도 실행됩니다. 바꾸고 싶을 때만 `RestaurantPOS.WPF/appsettings.template.json`을 `appsettings.json`으로 복사해 고칩니다.

| 키 | 기본값 | 설명 |
|---|---|---|
| `Database:Provider` | `Sqlite` | `Sqlite` 또는 `SqlServer` |
| `ConnectionStrings:Sqlite` | 비어 있음 | 비우면 `%LocalAppData%\RestaurantPOS\pos.db` |
| `ConnectionStrings:SqlServer` | `.\SQLEXPRESS`의 `RestaurantPOS` | SQL Server를 고를 때 사용 |
| `PaymentServer:Enabled` | 비어 있음 | `true`면 토스 테스트 결제(토스 모드). POS가 로컬 승인 서버를 함께 띄움. 비우거나 `false`면 데모 결제 |
| `Payments:Mode` | `Auto` | `Auto`는 `PaymentServer:Enabled`를 따름. `Demo`, `Toss`로 고정 가능 |
| `PaymentServer:Url` | `http://localhost:5117` | 승인 서버 주소(localhost만) |
| `PaymentServer:Path` | 비어 있음 | 승인 서버 실행 파일. 비우면 솔루션의 `RestaurantPOS.PaymentServer/bin/<구성>/net10.0-windows` |
| `Printing:Mode` | `Preview` | `Preview`(화면), `Printer`(기본 프린터), `Off`. 시스템 설정에서 고른 값이 우선 |
| `Preferences:Path` | 비어 있음 | 시스템 설정에서 고른 값을 저장할 파일. 비우면 `%LocalAppData%\RestaurantPOS\preferences.json` |

기존 DB를 처음 열면 승인 제공자와 판매 당시 품목명을 저장할 열 및 날짜별 주문 순번 테이블을 추가합니다. 기존 품목명은 업그레이드 시점에 남아 있는 메뉴 이름으로 채웁니다. 이후 주문은 판매 당시 이름을 보존합니다.

화면에서 고르는 값(테마, 출력 방식, 매장 이름과 전화번호, 영업일 마감 시각, 경과 시간 알림 기준)은 설정 › 시스템 설정에서 바꾸고 위의 환경설정 파일에 저장됩니다.

### 토스 테스트 결제 (선택)

토스페이먼츠 **테스트 키**로 실제와 같은 결제창을 띄워 본인 카드로 결제해 볼 수 있습니다. 테스트 환경이라 승인돼도 돈이 빠져나가지 않습니다. 소스에서 실행할 때만 쓰는 로컬 개발용 구성입니다.

1. [토스페이먼츠 개발자센터](https://developers.tosspayments.com)에서 **API 개별 연동 키**의 테스트 키(`test_ck_…`, `test_sk_…`)를 확인합니다. 결제위젯 키(`test_gck_…`)와 라이브 키는 쓰지 않습니다.
2. 키는 저장소 밖, 승인 서버의 User Secrets에만 둡니다.

   ```bash
   dotnet user-secrets set "TossPayments:ClientKey" "test_ck_..." --project RestaurantPOS.PaymentServer
   dotnet user-secrets set "TossPayments:SecretKey" "test_sk_..." --project RestaurantPOS.PaymentServer
   ```

3. `RestaurantPOS.WPF/appsettings.json`(git 제외)에서 토스 모드를 켭니다.

   ```json
   { "PaymentServer": { "Enabled": true } }
   ```

4. `dotnet run --project RestaurantPOS.WPF`로 실행합니다. 앱을 빌드할 때 승인 서버도 함께 빌드됩니다. POS는 시작할 때 `http://localhost:5117`에 승인 서버를 띄우고, 종료하면(강제 종료 포함) 정리합니다.

- 카드 결제를 누르면 별도 창에 토스 테스트 결제창이 열리고, 결제 다이얼로그와 시스템 설정에 "토스 테스트 결제 · 실제 출금 없음"이 표시됩니다.
- WPF 앱은 토스 키를 읽지 않습니다. 결제창은 승인 서버가 주는 페이지(클라이언트 키만 포함)를 열고, 승인·조회·취소는 승인 서버가 시크릿 키로 토스 API를 부릅니다. `appsettings.json`에 예전 방식의 `TossPayments` 키가 남아 있으면 쓰지 않고 로그에 경고만 남깁니다.
- 승인 서버가 뜨지 못하면(키 없음, 라이브 키, 포트 사용 중 등) 카드 결제에서 "로컬 승인 서버에 연결할 수 없습니다"와 이유를 보여 줍니다. 데모 결제로 바꾸지 않으며, 다시 시도하거나 현금으로 결제할 수 있습니다. 다시 시도할 때 서버가 꺼져 있으면 새로 띄웁니다.
- 릴리스 zip에는 승인 서버가 들어 있지 않아 항상 데모 결제로 동작합니다.
- 결제창에는 Microsoft Edge WebView2 런타임이 필요합니다(Windows 10/11에는 대부분 설치되어 있음).

## 테스트

```bash
dotnet test
```

SQLite 인메모리 DB에서 앱과 같은 모델로 검증하고, 파일 DB에 연결 두 개를 열어 일자별 주문번호의 동시 발급을 검증합니다. 추가 주문의 주방 출력 대상, 결제와 실패 시 롤백, 취소·재결제, 메뉴 취소·주문 취소·테이블 이동·합석과 저장 실패 시 롤백, 결제 내역 필터·집계·영업일·검색, 출력 문서 내용, 화면 크기별 배치 계산, 데모 시드, 주문·결제·테이블·설정 화면 ViewModel 흐름을 다룹니다. 토스 결제는 실제 키 없이 승인 서버의 시작 거부, 결제 페이지, 가짜 토스 API를 상대로 한 승인·조회·취소 대행과 로그 비밀값, 결과 주소 해석, 결제 방식 선택, 서버 프로세스 수명을 검증합니다. GitHub Actions는 경고를 오류로 처리해 빌드하고 테스트합니다.

## 알려진 한계

- 결제 내역의 **동기화 실패 재시도**는 상태를 '동기화됨'으로 바꾸는 단순 구현입니다. 결제사 조회·재전송은 하지 않습니다.
- 토스 결제는 **테스트 환경 전용**입니다. 승인 서버는 이 PC의 localhost에서만 도는 개발용 구성이고 라이브 키로는 시작하지 않습니다. 운영 배포(HTTPS 서버, 웹훅, 키 관리·교체)는 다루지 않습니다.
- 분할 결제(현금+카드), 할인, 테이블 배치 편집, 인원 수 표시는 지원하지 않습니다.
- 메뉴 취소·주문 취소·결제 취소에 **권한 구분이 없습니다**(직원 계정이나 관리자 확인 번호 없음).
- 영업일 마감 시각과 매장 정보는 **이 PC의 환경설정 파일**에 저장됩니다. POS를 여러 대 쓰면 대마다 맞춰야 합니다. 주문번호의 날짜는 영업일이 아니라 달력 날짜입니다.
- 주방 주문서 출력 실패 알림과 재출력은 테스트 대역으로 확인했고, 실제 프린터 장애로는 확인하지 않았습니다.
- 홀이 6개를 넘으면 구역 칩 줄이 가로로 스크롤되는데, 스크롤 막대가 칩 아래쪽에 겹쳐 보입니다.

## 프로젝트 구조

```text
RestaurantPOS
├─ .github/workflows/ci.yml
├─ RestaurantPOS.Core
├─ RestaurantPOS.Data
├─ RestaurantPOS.Services
├─ RestaurantPOS.WPF
├─ RestaurantPOS.Tests
└─ docs (스크린샷, GIF)
```
