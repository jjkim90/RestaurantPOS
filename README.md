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
- 카드 결제는 실제 승인 없이 진행되는 **데모 결제**로, 영수증과 주방 주문서는 **화면 미리보기**로 나옵니다(주방 주문서는 알림의 '보기'를 누르면 열립니다).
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

다크 테마도 지원합니다.

| 테이블 맵 | 주문 | 결제 내역 |
|---|---|---|
| ![다크 테이블 맵](docs/images/table-management-dark.png) | ![다크 주문](docs/images/order-management-dark.png) | ![다크 결제 내역](docs/images/payment-history-dark.png) |

## 핵심 문제와 해결

- **추가 주문이 주방에 중복으로 가는 문제**
  기존 주문과 새 주문을 같은 목록으로 다루면 추가 주문 때 이미 만든 메뉴까지 다시 출력됩니다.
  주문 항목을 "대기"와 "전송됨"으로 나누고, 주방으로 보내는 순간의 대기 항목만 주방 주문서로 찍습니다. 테스트로 고정해 두었습니다.

- **결제 상태가 어긋나는 문제**
  결제 기록 생성, 주문 완료, 테이블 비우기 중 일부만 저장되면 운영 상태가 꼬입니다.
  세 변경을 서비스 계층의 한 트랜잭션으로 묶었고, 결제 저장이 실패하면 셋 다 그대로 남는지 테스트합니다.

- **주방으로 보낸 뒤에는 고칠 수 없던 문제**
  손님이 메뉴를 취소하거나 다른 테이블에 잘못 입력하면 틀린 금액 그대로 결제할 수밖에 없었습니다.
  메뉴 취소(일부 수량은 남은 행과 사유가 적힌 취소 행으로 분할), 주문 전체 취소, 테이블 이동, 합석을 서비스의 한 트랜잭션으로 만들고, 합계·테이블 카드·영수증·결제 내역이 모두 "취소 제외" 한 함수의 값을 쓰게 했습니다. 스키마는 바꾸지 않았습니다.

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
| 데이터 | SQL Server 필수, 마이그레이션·스크립트 혼재 | SQLite 기본(SQL Server 선택), `EnsureCreated`와 시드로 일원화 |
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
- **TossPayments + WebView2** — 결제 키가 있으면 실제 결제창, 없으면 데모 결제
- **Serilog** — 파일 로그
- **xUnit** — SQLite 인메모리 DB로 서비스·ViewModel 테스트
- **Pretendard** — 한글 UI 글꼴(SIL OFL 1.1, `RestaurantPOS.WPF/Resources/Fonts`)

## 아키텍처

```text
View ─ ViewModel ─ Service ─ UnitOfWork/Repository ─ DbContext ─ SQLite | SQL Server
              └─ IAppDialogService · IToastService · IPrintService · ICardPaymentUi
```

| 프로젝트 | 역할 |
|---|---|
| `RestaurantPOS.Core` | 엔티티, DTO, Enum, 인터페이스 |
| `RestaurantPOS.Data` | `DbContext`와 EF 설정, 프로바이더 선택, 저장 시각 인터셉터, Repository·Unit of Work, 데모 시드 |
| `RestaurantPOS.Services` | 주문·결제·결제 내역·메뉴·출력 로직, 매핑 |
| `RestaurantPOS.WPF` | Prism 모듈(테이블·주문·결제 내역·메뉴·설정), 셸, 다이얼로그·토스트, 테마 |
| `RestaurantPOS.Tests` | 서비스·저장 규칙·ViewModel 테스트 |

## 설정

설정 파일 없이도 실행됩니다. 바꾸고 싶을 때만 `RestaurantPOS.WPF/appsettings.template.json`을 `appsettings.json`으로 복사해 고칩니다.

| 키 | 기본값 | 설명 |
|---|---|---|
| `Database:Provider` | `Sqlite` | `Sqlite` 또는 `SqlServer` |
| `ConnectionStrings:Sqlite` | 비어 있음 | 비우면 `%LocalAppData%\RestaurantPOS\pos.db` |
| `ConnectionStrings:SqlServer` | `.\SQLEXPRESS`의 `RestaurantPOS` | SQL Server를 고를 때 사용 |
| `Payments:Mode` | `Auto` | `Auto`는 토스 키가 있으면 실제 결제, 없으면 데모 결제. `Demo`, `Toss`로 고정 가능 |
| `TossPayments:ClientKey`, `SecretKey` | 비어 있음 | 토스페이먼츠 테스트 키 |
| `Printing:Mode` | `Preview` | `Preview`(화면), `Printer`(기본 프린터), `Off`. 시스템 설정에서 고른 값이 우선 |
| `Preferences:Path` | 비어 있음 | 시스템 설정에서 고른 값을 저장할 파일. 비우면 `%LocalAppData%\RestaurantPOS\preferences.json` |

화면에서 고르는 값(테마, 출력 방식, 매장 이름과 전화번호, 영업일 마감 시각, 경과 시간 알림 기준)은 설정 › 시스템 설정에서 바꾸고 위의 환경설정 파일에 저장됩니다.

## 테스트

```bash
dotnet test
```

SQLite 인메모리 DB에서 앱과 같은 모델로 166개 테스트를 실행합니다. 추가 주문의 주방 출력 대상, 결제와 실패 시 롤백, 취소·재결제, 메뉴 취소·주문 취소·테이블 이동·합석과 저장 실패 시 롤백, 결제 내역 필터·집계·영업일·검색, 출력 문서 내용, 화면 크기별 배치 계산, 데모 시드, 주문·결제·테이블·설정 화면 ViewModel 흐름을 다룹니다. GitHub Actions는 경고를 오류로 처리해 빌드하고 테스트합니다.

## 알려진 한계

- 결제 내역의 **동기화 실패 재시도**는 상태를 '동기화됨'으로 바꾸는 단순 구현입니다. 결제사 조회·재전송은 하지 않습니다.
- 토스페이먼츠 실제 승인 흐름은 코드에 있지만, 이번 개선의 검증은 데모 결제로 했습니다. 실제 결제창은 테스트 키와 WebView2 런타임이 필요합니다.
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
