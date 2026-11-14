using Microsoft.EntityFrameworkCore;
using RestaurantPOS.Core.DTOs;
using RestaurantPOS.Core.Entities;
using RestaurantPOS.Core.Enums;
using RestaurantPOS.Core.Interfaces;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using RestaurantPOS.WPF.Modules.TableModule.ViewModels;
using RestaurantPOS.WPF.Modules.TableModule.Views;
using Serilog;
using System.Collections.ObjectModel;

namespace RestaurantPOS.WPF.Modules.SettingsModule.ViewModels
{
    /// <summary>Hall and table maintenance. Takeout/delivery/waiting areas are system halls and are not listed.</summary>
    public class TableSettingsViewModel : BindableBase, INavigationAware
    {
        private readonly ITableService _tableService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAppDialogService _dialogService;
        private readonly IToastService _toastService;
        private readonly List<TableDetailViewModel> _allTables = new();

        private SpaceViewModel? _selectedSpace;
        private bool _isLoading;

        public TableSettingsViewModel(ITableService tableService, IUnitOfWork unitOfWork, IAppDialogService dialogService, IToastService toastService)
        {
            _tableService = tableService;
            _unitOfWork = unitOfWork;
            _dialogService = dialogService;
            _toastService = toastService;

            AddSpaceCommand = new DelegateCommand(async () => await AddSpaceAsync());
            EditSpaceCommand = new DelegateCommand<SpaceViewModel>(async s => await EditSpaceAsync(s));
            DeleteSpaceCommand = new DelegateCommand<SpaceViewModel>(async s => await DeleteSpaceAsync(s));
            AddTableCommand = new DelegateCommand(async () => await AddTableAsync()).ObservesCanExecute(() => CanAddTable);
            EditTableCommand = new DelegateCommand<TableDetailViewModel>(async t => await EditTableAsync(t));
            DeleteTableCommand = new DelegateCommand<TableDetailViewModel>(async t => await DeleteTableAsync(t));
        }

        public ObservableCollection<SpaceViewModel> Spaces { get; } = new();
        public ObservableCollection<TableDetailViewModel> Tables { get; } = new();

        public SpaceViewModel? SelectedSpace
        {
            get => _selectedSpace;
            set
            {
                if (SetProperty(ref _selectedSpace, value))
                {
                    RaisePropertyChanged(nameof(CanAddTable));
                    RaisePropertyChanged(nameof(SelectedSpaceName));
                    FilterTables();
                }
            }
        }

        public string SelectedSpaceName => SelectedSpace?.SpaceName ?? string.Empty;
        public bool CanAddTable => SelectedSpace != null;
        public bool HasNoSpaces => !IsLoading && Spaces.Count == 0;
        public bool HasNoTables => SelectedSpace != null && Tables.Count == 0;

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                SetProperty(ref _isLoading, value);
                RaisePropertyChanged(nameof(HasNoSpaces));
            }
        }

        public DelegateCommand AddSpaceCommand { get; }
        public DelegateCommand<SpaceViewModel> EditSpaceCommand { get; }
        public DelegateCommand<SpaceViewModel> DeleteSpaceCommand { get; }
        public DelegateCommand AddTableCommand { get; }
        public DelegateCommand<TableDetailViewModel> EditTableCommand { get; }
        public DelegateCommand<TableDetailViewModel> DeleteTableCommand { get; }

        private async Task LoadDataAsync(int? selectSpaceId = null)
        {
            var keepId = selectSpaceId ?? SelectedSpace?.SpaceId;
            try
            {
                IsLoading = true;
                _unitOfWork.ClearChangeTracker();

                var spaces = await _unitOfWork.SpaceRepository.Query()
                    .AsNoTracking()
                    .Include(s => s.Tables.Where(t => !t.IsDeleted))
                    .Where(s => !s.IsSystem)
                    .OrderBy(s => s.SpaceId)
                    .ToListAsync();

                var tables = await _unitOfWork.TableRepository.Query()
                    .AsNoTracking()
                    .Include(t => t.Space)
                    .Where(t => !t.IsDeleted && !t.Space.IsSystem)
                    .OrderBy(t => t.TableNumber)
                    .ToListAsync();

                _allTables.Clear();
                _allTables.AddRange(tables.Select(t => new TableDetailViewModel(t)));

                Spaces.Clear();
                foreach (var space in spaces)
                {
                    Spaces.Add(new SpaceViewModel(space, space.Tables.Select(t => new TableViewModel(t)).ToList()));
                }

                var target = Spaces.FirstOrDefault(s => s.SpaceId == keepId) ?? Spaces.FirstOrDefault();
                if (ReferenceEquals(target, _selectedSpace))
                {
                    FilterTables();
                }
                else
                {
                    SelectedSpace = target;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "홀/테이블 목록 로드 실패");
                _toastService.Show("홀과 테이블 목록을 불러오지 못했습니다.", ToastKind.Error);
            }
            finally
            {
                IsLoading = false;
                RaisePropertyChanged(nameof(HasNoSpaces));
            }
        }

        private void FilterTables()
        {
            Tables.Clear();
            if (SelectedSpace != null)
            {
                foreach (var table in _allTables.Where(t => t.SpaceId == SelectedSpace.SpaceId))
                {
                    Tables.Add(table);
                }
            }

            RaisePropertyChanged(nameof(HasNoTables));
        }

        private async Task AddSpaceAsync()
        {
            var form = new SpaceEditDialogViewModel();
            form.Initialize();
            if (await _dialogService.ShowAsync(new SpaceEditDialog { DataContext = form }) is not SpaceEditDialogViewModel result)
            {
                return;
            }

            await RunAsync("홀을 추가하지 못했습니다", async () =>
            {
                var created = await _tableService.CreateSpaceAsync(new CreateSpaceDto { SpaceName = result.SpaceName.Trim(), IsActive = result.IsActive });
                await LoadDataAsync(created?.SpaceId);
                _toastService.Show($"'{result.SpaceName.Trim()}' 홀을 추가했습니다.");
            });
        }

        private async Task EditSpaceAsync(SpaceViewModel? space)
        {
            if (space == null || space.IsSystem)
            {
                return;
            }

            var form = new SpaceEditDialogViewModel();
            form.Initialize(space);
            if (await _dialogService.ShowAsync(new SpaceEditDialog { DataContext = form }) is not SpaceEditDialogViewModel result)
            {
                return;
            }

            await RunAsync("홀을 수정하지 못했습니다", async () =>
            {
                await _tableService.UpdateSpaceAsync(space.SpaceId, new UpdateSpaceDto { SpaceName = result.SpaceName.Trim(), IsActive = result.IsActive });
                await LoadDataAsync(space.SpaceId);
                _toastService.Show("홀을 수정했습니다.");
            });
        }

        private async Task DeleteSpaceAsync(SpaceViewModel? space)
        {
            if (space == null || space.IsSystem)
            {
                return;
            }

            var occupied = _allTables.Count(t => t.SpaceId == space.SpaceId && t.Status == TableStatus.Occupied);
            if (occupied > 0)
            {
                await _dialogService.AlertAsync("사용 중인 테이블이 있습니다",
                    $"'{space.SpaceName}'에 사용 중인 테이블이 {occupied}개 있습니다. 결제를 마친 뒤 삭제하세요.", DialogTone.Warning);
                return;
            }

            var confirmed = await _dialogService.ConfirmAsync(
                "홀을 삭제할까요?",
                $"'{space.SpaceName}' 홀과 이 홀의 테이블 {space.TableCount}개를 함께 삭제합니다. 지난 결제 기록은 그대로 남습니다.",
                "삭제",
                "취소",
                destructive: true);
            if (!confirmed)
            {
                return;
            }

            await RunAsync("홀을 삭제하지 못했습니다", async () =>
            {
                await _tableService.DeleteSpaceAsync(space.SpaceId);
                await LoadDataAsync(SelectedSpace?.SpaceId == space.SpaceId ? null : SelectedSpace?.SpaceId);
                _toastService.Show($"'{space.SpaceName}' 홀을 삭제했습니다.");
            });
        }

        private async Task AddTableAsync()
        {
            var space = SelectedSpace;
            if (space == null)
            {
                return;
            }

            var form = new TableEditDialogViewModel();
            form.InitializeForAdd(Tables.Any() ? Tables.Max(t => t.TableNumber) + 1 : 1);
            if (await _dialogService.ShowAsync(new TableEditDialog { DataContext = form }) is not TableEditDialogViewModel result)
            {
                return;
            }

            await RunAsync("테이블을 추가하지 못했습니다", async () =>
            {
                await _tableService.CreateTableAsync(new CreateTableDto
                {
                    SpaceId = space.SpaceId,
                    TableName = result.TableName.Trim(),
                    TableNumber = result.TableNumber,
                    TableStatus = TableStatus.Available,
                    IsEditable = true
                });
                await LoadDataAsync(space.SpaceId);
                _toastService.Show($"'{result.TableName.Trim()}' 테이블을 추가했습니다.");
            });
        }

        private async Task EditTableAsync(TableDetailViewModel? table)
        {
            if (table == null)
            {
                return;
            }

            var form = new TableEditDialogViewModel();
            form.InitializeForEdit(new TableViewModel(new TableDto
            {
                TableId = table.TableId,
                TableName = table.TableName,
                TableNumber = table.TableNumber,
                TableStatus = table.Status
            }));
            if (await _dialogService.ShowAsync(new TableEditDialog { DataContext = form }) is not TableEditDialogViewModel result)
            {
                return;
            }

            await RunAsync("테이블을 수정하지 못했습니다", async () =>
            {
                await _tableService.UpdateTableAsync(table.TableId, new UpdateTableDto
                {
                    TableName = result.TableName.Trim(),
                    TableNumber = result.TableNumber,
                    TableStatus = result.SelectedTableStatus.Value
                });
                await LoadDataAsync(table.SpaceId);
                _toastService.Show("테이블을 수정했습니다.");
            });
        }

        private async Task DeleteTableAsync(TableDetailViewModel? table)
        {
            if (table == null)
            {
                return;
            }

            if (table.Status == TableStatus.Occupied)
            {
                await _dialogService.AlertAsync("사용 중인 테이블입니다", $"'{table.TableName}'은(는) 주문이 열려 있어 삭제할 수 없습니다. 결제를 마친 뒤 삭제하세요.", DialogTone.Warning);
                return;
            }

            var confirmed = await _dialogService.ConfirmAsync("테이블을 삭제할까요?", $"'{table.TableName}' 테이블을 삭제합니다.", "삭제", "취소", destructive: true);
            if (!confirmed)
            {
                return;
            }

            await RunAsync("테이블을 삭제하지 못했습니다", async () =>
            {
                await _tableService.DeleteTableAsync(table.TableId);
                await LoadDataAsync(table.SpaceId);
                _toastService.Show($"'{table.TableName}' 테이블을 삭제했습니다.");
            });
        }

        private async Task RunAsync(string failureTitle, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                Log.Error(ex, failureTitle);
                var detail = ex.InnerException != null ? $"{ex.Message}\n{ex.InnerException.Message}" : ex.Message;
                await _dialogService.AlertAsync(failureTitle, detail, DialogTone.Danger);
            }
            finally
            {
                _unitOfWork.ClearChangeTracker();
            }
        }

        public void OnNavigatedTo(NavigationContext navigationContext) => _ = LoadDataAsync();

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
        }
    }

    /// <summary>Table row for settings. Status colors live in the view, not here.</summary>
    public class TableDetailViewModel : BindableBase
    {
        private readonly Table _table;

        public TableDetailViewModel(Table table)
        {
            _table = table;
        }

        public int TableId => _table.TableId;
        public string TableName => _table.TableName;
        public int TableNumber => _table.TableNumber;
        public int SpaceId => _table.SpaceId;
        public string SpaceName => _table.Space?.SpaceName ?? string.Empty;
        public TableStatus Status => _table.TableStatus;
        public bool IsOccupied => Status == TableStatus.Occupied;
        public DateTime CreatedAt => _table.CreatedAt;

        public string StatusText => Status switch
        {
            TableStatus.Available => "사용 가능",
            TableStatus.Occupied => "사용 중",
            TableStatus.PaymentPending => "결제 대기",
            TableStatus.Reserved => "예약됨",
            TableStatus.Cleaning => "정리 중",
            _ => "알 수 없음"
        };
    }
}
