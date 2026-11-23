using DryIoc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.Data.Context;
using RestaurantPOS.Data.Repositories;
using RestaurantPOS.Data.Seeders;
using RestaurantPOS.Services;
using RestaurantPOS.Services.Services;
using RestaurantPOS.WPF.Infrastructure;
using RestaurantPOS.WPF.Infrastructure.Data;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Infrastructure.Payments;
using RestaurantPOS.WPF.Infrastructure.Preferences;
using RestaurantPOS.WPF.Infrastructure.Printing;
using RestaurantPOS.WPF.Infrastructure.Time;
using RestaurantPOS.WPF.Modules.OrderModule.Services;
using RestaurantPOS.WPF.Infrastructure.Theming;
using RestaurantPOS.WPF.Modules.TableModule;
using RestaurantPOS.WPF.Modules.OrderModule;
using RestaurantPOS.WPF.Modules.MenuModule;
using RestaurantPOS.WPF.Modules.SettingsModule;
using RestaurantPOS.WPF.Modules.PaymentHistoryModule;
using RestaurantPOS.WPF.ViewModels;
using Serilog;
using System;
using System.IO;
using System.Windows;

namespace RestaurantPOS.WPF
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : PrismApplication
    {
        // 토스 모드에서 함께 띄우는 로컬 승인 서버. 종료할 때 정리한다(비정상 종료는 Job Object가 정리).
        private PaymentServerProcess? _paymentServer;

        protected override Window CreateShell()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("CreateShell 시작");
                
                // 저장된 화면 테마(기본 라이트)로 디자인 토큰 팔레트와 WPF-UI 테마 적용
                var preferences = Container.Resolve<IUserPreferences>();
                Container.Resolve<IThemeService>().Apply(preferences.Theme);

                // 시스템 설정에서 고른 출력 방식이 있으면 설정 파일(Printing:Mode)보다 우선한다.
                var printService = Container.Resolve<IPrintService>();
                if (preferences.PrintMode is { } printMode)
                {
                    printService.Mode = printMode;
                }

                // 시스템 설정에서 정한 매장 정보를 영수증 머리에 쓴다.
                if (!string.IsNullOrWhiteSpace(preferences.StoreName))
                {
                    printService.StoreName = preferences.StoreName;
                }

                if (preferences.StorePhone != null)
                {
                    printService.StorePhone = preferences.StorePhone;
                }
                
                var mainWindow = Container.Resolve<MainWindow>();
                
                mainWindow.Show();
                System.Diagnostics.Debug.WriteLine("MainWindow.Show() 호출 완료");
                
                return mainWindow;
            }
            catch (Exception ex)
            {
                // 셸을 만들지 못했으니 앱 다이얼로그 계층도 없다. 최소한의 창으로 원인을 알리고 종료한다.
                Log.Fatal(ex, "CreateShell에서 오류 발생");
                ShowStartupFailure(ex);
                throw;
            }
        }

        private static void ShowStartupFailure(Exception ex)
        {
            var detail = ex.InnerException != null ? $"{ex.Message}\n{ex.InnerException.Message}" : ex.Message;
            var window = new Window
            {
                Title = "RestaurantPOS",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Content = new System.Windows.Controls.TextBlock
                {
                    Margin = new Thickness(24),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15,
                    Text = $"프로그램을 시작하지 못했습니다.\n\n{detail}\n\n로그 폴더(logs)의 기록을 확인하세요."
                }
            };
            window.ShowDialog();
        }

        protected override void ConfigureModuleCatalog(IModuleCatalog moduleCatalog)
        {
            moduleCatalog.AddModule<TableModule>();
            moduleCatalog.AddModule<OrderModule>();
            moduleCatalog.AddModule<MenuModule>();
            moduleCatalog.AddModule<SettingsModule>();
            moduleCatalog.AddModule<PaymentHistoryModule>();
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            System.Diagnostics.Debug.WriteLine("RegisterTypes 시작");
            
            // Serilog 설정
            ConfigureLogging();

            // 설정 파일(appsettings.json)은 없어도 된다. 없으면 SQLite 기본값으로 실행한다.
            var configuration = BuildConfiguration();
            containerRegistry.RegisterInstance<IConfiguration>(configuration);

            // DbContext 등록 - Database:Provider(기본 Sqlite)와 ConnectionStrings:<Provider>로 결정한다.
            // 잘못된 설정은 처음 쓰는 시점(OnInitialized)에 예외가 나서 앱 다이얼로그로 안내된다.
            containerRegistry.RegisterSingleton<DatabaseTarget>(() =>
            {
                var provider = configuration["Database:Provider"];
                var name = string.IsNullOrWhiteSpace(provider) ? RestaurantDatabase.SqliteProvider : provider.Trim();
                var target = RestaurantDatabase.Resolve(name, configuration.GetConnectionString(name));
                Log.Information("데이터베이스: {Provider} {Location}", target.Provider, target.Location);
                return target;
            });
            containerRegistry.RegisterSingleton<DbContextOptions<RestaurantContext>>(
                container => RestaurantDatabase.BuildOptions(container.Resolve<DatabaseTarget>()));
            containerRegistry.RegisterScoped<RestaurantContext>();

            // Repository 및 UnitOfWork 등록
            containerRegistry.RegisterScoped<IUnitOfWork, UnitOfWork>();
            containerRegistry.RegisterScoped(typeof(IRepository<>), typeof(GenericRepository<>));

            // Seeder 등록
            containerRegistry.RegisterScoped<DatabaseSeeder>();
            containerRegistry.RegisterSingleton<IDemoDataService, DemoDataService>();

            // 테마 서비스와 셸 상태 등록
            containerRegistry.RegisterSingleton<IThemeService, ThemeService>();
            containerRegistry.RegisterSingleton<IUserPreferences>(() => UserPreferences.Create(configuration["Preferences:Path"]));
            containerRegistry.RegisterInstance<TimeProvider>(TimeProvider.System);
            containerRegistry.RegisterSingleton<IBusinessClock, BusinessClock>();
            containerRegistry.RegisterSingleton<ShellViewModel>();
            containerRegistry.RegisterSingleton<IAppDialogService, AppDialogService>();
            containerRegistry.RegisterSingleton<IToastService, ToastService>();

            // Memory Cache 등록
            containerRegistry.RegisterSingleton<IMemoryCache>(() => new MemoryCache(new MemoryCacheOptions()));

            // ServiceScopeFactory 등록 (DryIoc 용)
            containerRegistry.RegisterSingleton<IServiceScopeFactory>(() => new DryIocServiceScopeFactory(Container.GetContainer()));

            // Services 등록
            containerRegistry.RegisterScoped<ITableService, TableService>();
            containerRegistry.RegisterSingleton<IMenuCacheService, MenuCacheService>();
            containerRegistry.RegisterScoped<IOrderService, OrderService>();
            containerRegistry.RegisterSingleton<IPrintPreview, PrintPreviewHost>();
            containerRegistry.RegisterSingleton<IPrintService, PrintService>();
            containerRegistry.RegisterScoped<IMenuManagementService, MenuManagementService>();
            containerRegistry.RegisterScoped<IPaymentHistoryService, PaymentHistoryService>();
            containerRegistry.RegisterSingleton<IPaymentSyncService, PaymentSyncService>();
            
            // Serilog ILogger 등록
            containerRegistry.RegisterInstance<ILogger>(Log.Logger);
            
            // 결제: 토스페이먼츠 키가 있으면 실제 결제창, 없으면 데모 결제(Payments:Mode = Auto | Demo | Toss)
            containerRegistry.RegisterScoped<ITossPaymentsService, TossPaymentsService>();
            if (UseDemoPayments(configuration))
            {
                containerRegistry.RegisterScoped<FakeTossPaymentsService>();
                containerRegistry.Register<ICardPaymentUi, SimulatedCardPaymentUi>();
                Log.Information("결제: 데모 결제(실제 승인 없음)");
            }
            else
            {
                _paymentServer = new PaymentServerProcess(PaymentServerOptions.From(configuration, AppContext.BaseDirectory), Log.Logger);
                containerRegistry.RegisterInstance(_paymentServer);
                containerRegistry.Register<ICardPaymentUi, TossCardPaymentUi>();
                Log.Information("결제: 토스페이먼츠 (로컬 승인 서버 {Url})", _paymentServer.BaseAddress);
            }
        }

        private static bool UseDemoPayments(IConfiguration configuration)
        {
            var mode = configuration["Payments:Mode"]?.Trim();
            if (string.Equals(mode, "Demo", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(mode, "Toss", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(mode) && !string.Equals(mode, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                Log.Warning("알 수 없는 Payments:Mode 값 {Mode}, Auto로 처리합니다.", mode);
            }

            var hasKeys = !string.IsNullOrWhiteSpace(configuration["TossPayments:ClientKey"]) &&
                          !string.IsNullOrWhiteSpace(configuration["TossPayments:SecretKey"]);
            return !hasKeys;
        }

        protected override async void OnInitialized()
        {
            base.OnInitialized();

            // 화면 시작을 막지 않고 승인 서버를 띄운다. 결과는 카드 결제를 시작할 때 확인한다.
            _paymentServer?.Start();

            try
            {
                // 데이터베이스 마이그레이션 및 시드 데이터 생성
                using (var scope = Container.CreateScope())
                {
                    var context = scope.Resolve<RestaurantContext>();
                    
                    // 데이터베이스가 없으면 생성
                    await RestaurantSchema.EnsureCurrentAsync(context);
                    
                    // 시드 데이터 생성
                    var seeder = scope.Resolve<DatabaseSeeder>();
                    await seeder.SeedAsync(businessDayCutoffHour: Container.Resolve<IUserPreferences>().BusinessDayCutoffHour);
                }

                // Warm-up: EF Core 및 메뉴 데이터 캐시 사전 로딩
                using (var warmupScope = Container.CreateScope())
                {
                    var warmupContext = warmupScope.Resolve<RestaurantContext>();
                    // 간단한 쿼리로 EF Core 초기화
                    _ = await warmupContext.Categories.AnyAsync();
                    
                    // 메뉴 캐시 서비스로 카테고리와 첫 번째 카테고리의 메뉴 아이템 미리 로드
                    var menuCacheService = warmupScope.Resolve<IMenuCacheService>();
                    var categories = await menuCacheService.GetCategoriesAsync();
                    if (categories.Any())
                    {
                        // 첫 번째 카테고리의 메뉴 아이템도 미리 캐싱
                        await menuCacheService.GetMenuItemsByCategoryAsync(categories.First().CategoryId);
                    }
                }
                

                // 초기 화면으로 TableManagementView 표시 (Prism Navigation 사용)
                var regionManager = Container.Resolve<Prism.Regions.IRegionManager>();
                Container.Resolve<ShellViewModel>().AttachToRegion(regionManager.Regions["MainRegion"]);
                regionManager.RequestNavigate("MainRegion", "TableManagementView");

                Log.Information("애플리케이션이 성공적으로 초기화되었습니다.");
            }
            catch (Exception ex)
            {
                // 셸은 떠 있으므로 앱 다이얼로그로 원인을 보여 준 뒤 종료한다.
                Log.Fatal(ex, "애플리케이션 초기화 중 오류가 발생했습니다.");
                await Container.Resolve<IAppDialogService>().AlertAsync(
                    "데이터를 준비하지 못했습니다",
                    $"데이터베이스를 열거나 초기 데이터를 만드는 중 오류가 났습니다.\n{ex.GetBaseException().Message}\n\n설정 파일(appsettings.json)의 데이터베이스 항목을 확인하세요. 확인을 누르면 종료합니다.",
                    DialogTone.Danger,
                    "종료");
                Current.Shutdown();
            }
        }

        private IConfiguration BuildConfiguration()
        {
            try
            {
                // 현재 실행 디렉토리 확인
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                System.Diagnostics.Debug.WriteLine($"Configuration BaseDirectory: {baseDirectory}");
                Log.Information("Configuration BaseDirectory: {BaseDirectory}", baseDirectory);
                
                // appsettings.json 파일 경로 확인
                var settingsPath = Path.Combine(baseDirectory, "appsettings.json");
                System.Diagnostics.Debug.WriteLine($"Looking for appsettings.json at: {settingsPath}");
                Log.Information("Looking for appsettings.json at: {SettingsPath}", settingsPath);
                
                // 파일 존재 여부 확인
                if (File.Exists(settingsPath))
                {
                    System.Diagnostics.Debug.WriteLine("appsettings.json found!");
                    Log.Information("appsettings.json file found successfully");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("appsettings.json NOT found!");
                    Log.Warning("appsettings.json file not found at {SettingsPath}", settingsPath);
                }
                
                var builder = new ConfigurationBuilder()
                    .SetBasePath(baseDirectory)
                    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);  // WSL 환경 호환성을 위해 false로 설정

                System.Diagnostics.Debug.WriteLine("Building configuration...");
                var configuration = builder.Build();
                
                // 설정 내용 확인
                var tossPaymentsSection = configuration.GetSection("TossPayments");
                if (tossPaymentsSection.Exists())
                {
                    System.Diagnostics.Debug.WriteLine("TossPayments section found in configuration");
                    Log.Information("TossPayments configuration section loaded successfully");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("TossPayments section NOT found in configuration");
                    Log.Warning("TossPayments configuration section not found");
                }
                
                System.Diagnostics.Debug.WriteLine("Configuration built successfully");
                Log.Information("Configuration built successfully");
                
                return configuration;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"BuildConfiguration error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                Log.Error(ex, "Failed to build configuration");
                
                // 오류 시 빈 Configuration 반환
                return new ConfigurationBuilder().Build();
            }
        }

        private void ConfigureLogging()
        {
            var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "restaurantpos-.txt");
            
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Debug()
                .WriteTo.File(logPath, rollingInterval: RollingInterval.Day)
                .CreateLogger();
                
            System.Diagnostics.Debug.WriteLine("Serilog 설정 완료");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _paymentServer?.Dispose();
            Log.CloseAndFlush();
            base.OnExit(e);
        }
    }
}
