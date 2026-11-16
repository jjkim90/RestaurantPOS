RestaurantPOS (Windows 10/11, x64)

실행
  RestaurantPOS.WPF.exe를 실행합니다. .NET 런타임이 들어 있어 따로 설치할 것이 없습니다.
  처음 실행할 때 데모 데이터베이스를 만들고, 영업 중인 매장 예시(진행 중 주문, 최근 결제)를 채웁니다.

데이터
  %LocalAppData%\RestaurantPOS\pos.db (SQLite)
  설정 > 시스템 설정 > 데모 데이터로 초기화를 누르면 처음 상태로 돌아갑니다.

데모 모드
  카드 결제: 결제 키가 없으면 실제 승인 없이 진행되는 데모 결제로 동작합니다.
  출력: 영수증은 화면 미리보기로 띄우고, 주방 주문서는 알림의 '보기'를 누르면 열립니다. 시스템 설정에서 프린터·끄기로 바꿀 수 있습니다.

시스템 설정
  설정 > 시스템 설정에서 매장 이름과 전화번호(영수증 머리), 영업일 마감 시각(기본 05:00), 테이블 경과 시간 알림 기준을 바꿉니다.
  고른 값은 %LocalAppData%\RestaurantPOS\preferences.json에 저장됩니다.

설정 바꾸기 (선택)
  appsettings.template.json을 같은 폴더에 appsettings.json으로 복사해 고칩니다.
  SQL Server 사용, 토스페이먼츠 테스트 키, 출력 방식 등을 바꿀 수 있습니다.
  토스페이먼츠 결제창을 쓰려면 Microsoft Edge WebView2 런타임이 필요합니다(Windows 10/11에 대부분 설치되어 있음).

로그
  실행 파일 옆 logs 폴더

소스와 안내
  https://github.com/jjkim90/RestaurantPOS

라이선스
  licenses 폴더의 Pretendard 글꼴 라이선스와 서드파티 구성 요소 목록을 참고하세요.
