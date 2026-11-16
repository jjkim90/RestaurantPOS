using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.TableModule.ViewModels;
using Serilog;

namespace RestaurantPOS.WPF.Modules.TableModule.Services
{
    public class TableUIService : ITableUIService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IRegionManager _regionManager;
        private readonly IAppDialogService _dialogService;

        public TableUIService(IUnitOfWork unitOfWork, IRegionManager regionManager, IAppDialogService dialogService)
        {
            _unitOfWork = unitOfWork;
            _regionManager = regionManager;
            _dialogService = dialogService;
        }

        public async Task ShowTableOptionsAsync(TableViewModel table)
        {
            try
            {
                // 빈 테이블과 사용중 테이블은 바로 주문 화면으로 이동. 테이블 상태는 첫 주방 전송 때만 바뀜.
                if (table.IsAvailable || table.IsOccupied)
                {
                    await MoveToOrderScreenAsync(table.TableId);
                    return;
                }

                // 예약됨·정리중 테이블은 사용 가능 상태로 돌릴지 확인
                var release = await _dialogService.ConfirmAsync(
                    table.DisplayName,
                    $"현재 '{table.StatusText}' 상태입니다. 사용 가능한 테이블로 바꿀까요?",
                    "사용 가능으로 변경",
                    "닫기");
                if (release)
                {
                    await ChangeTableStatusAsync(table.TableId, Core.Enums.TableStatus.Available);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "테이블 처리 실패 - TableId: {TableId}", table.TableId);
                await _dialogService.AlertAsync("테이블을 열 수 없습니다", ex.Message, DialogTone.Danger);
            }
        }

        public async Task ChangeTableStatusAsync(int tableId, Core.Enums.TableStatus newStatus)
        {
            try
            {
                var exists = await _unitOfWork.TableRepository.Query()
                    .AsNoTracking()
                    .AnyAsync(t => t.TableId == tableId);
                if (!exists)
                {
                    throw new InvalidOperationException($"테이블(ID {tableId})을 찾을 수 없습니다.");
                }

                var table = await _unitOfWork.TableRepository.GetByIdAsync(tableId);
                if (table != null)
                {
                    table.TableStatus = newStatus;
                    table.UpdatedAt = DateTime.Now;
                    _unitOfWork.TableRepository.Update(table);
                    await _unitOfWork.SaveChangesAsync();
                    _unitOfWork.ClearChangeTracker();
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "테이블 상태 변경 실패 - TableId: {TableId}", tableId);
                await _dialogService.AlertAsync("테이블 상태를 바꾸지 못했습니다", ex.Message, DialogTone.Danger);
            }
        }

        public Task MoveToOrderScreenAsync(int tableId)
        {
            var parameters = new NavigationParameters
            {
                { "tableId", tableId }
            };

            _regionManager.RequestNavigate("MainRegion", new Uri("OrderManagementView", UriKind.Relative), result =>
            {
                if (result.Result != true && result.Error != null)
                {
                    Log.Error(result.Error, "주문 화면 이동 실패 - TableId: {TableId}", tableId);
                    _ = _dialogService.AlertAsync("주문 화면을 열 수 없습니다", result.Error.Message, DialogTone.Danger);
                }
            }, parameters);

            return Task.CompletedTask;
        }
    }
}
