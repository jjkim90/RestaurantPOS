using RestaurantPOS.Core.Enums;
using RestaurantPOS.WPF.Infrastructure.Dialogs;
using System.Collections.ObjectModel;

namespace RestaurantPOS.WPF.Modules.TableModule.ViewModels
{
    /// <summary>Add/edit table form on the in-app dialog layer. Closes with itself on save, null on cancel.</summary>
    public class TableEditDialogViewModel : BindableBase, IDialogContent
    {
        public class TableStatusItem
        {
            public string DisplayName { get; set; } = string.Empty;
            public TableStatus Value { get; set; }
        }

        private string _title = "테이블 추가";
        private string _tableName = string.Empty;
        private int _tableNumber = 1;
        private bool _isStatusEditable = true;
        private TableStatusItem _selectedTableStatus;
        private int _originalTableId;
        private string _originalTableName = string.Empty;

        public TableEditDialogViewModel()
        {
            SaveCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(this)), CanSave);
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));

            TableStatuses = new ObservableCollection<TableStatusItem>
            {
                new() { DisplayName = "사용 가능", Value = TableStatus.Available },
                new() { DisplayName = "사용 중", Value = TableStatus.Occupied },
                new() { DisplayName = "예약됨", Value = TableStatus.Reserved },
                new() { DisplayName = "정리 중", Value = TableStatus.Cleaning }
            };
            _selectedTableStatus = TableStatuses.First(s => s.Value == TableStatus.Available);
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public string TableName
        {
            get => _tableName;
            set
            {
                SetProperty(ref _tableName, value);
                SaveCommand.RaiseCanExecuteChanged();
            }
        }

        public int TableNumber
        {
            get => _tableNumber;
            set
            {
                SetProperty(ref _tableNumber, value);
                RaisePropertyChanged(nameof(TableNumberInput));
            }
        }

        /// <summary>NumberBox works with double?; table numbers start at 1.</summary>
        public double? TableNumberInput
        {
            get => TableNumber;
            set => TableNumber = (int)Math.Max(1, Math.Round(value ?? 1));
        }

        /// <summary>Occupied tables keep their status; a new table always starts available.</summary>
        public bool IsStatusEditable
        {
            get => _isStatusEditable;
            set => SetProperty(ref _isStatusEditable, value);
        }

        public TableStatusItem SelectedTableStatus
        {
            get => _selectedTableStatus;
            set => SetProperty(ref _selectedTableStatus, value);
        }

        public ObservableCollection<TableStatusItem> TableStatuses { get; }

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public void InitializeForAdd(int nextTableNumber)
        {
            Title = "테이블 추가";
            TableName = string.Empty;
            TableNumber = nextTableNumber;
            SelectedTableStatus = TableStatuses.First(s => s.Value == TableStatus.Available);
            IsStatusEditable = false;
            _originalTableId = 0;
            _originalTableName = string.Empty;
        }

        public void InitializeForEdit(TableViewModel table)
        {
            Title = "테이블 수정";
            TableName = table.DisplayName;
            TableNumber = table.TableNumber;

            var status = Enum.Parse<TableStatus>(table.TableStatus);
            SelectedTableStatus = TableStatuses.FirstOrDefault(s => s.Value == status)
                ?? TableStatuses.First(s => s.Value == TableStatus.Available);
            IsStatusEditable = status != TableStatus.Occupied;
            _originalTableId = table.TableId;
            _originalTableName = table.DisplayName;
        }

        public int GetOriginalTableId() => _originalTableId;

        public bool IsNameChanged() => _originalTableName != TableName;

        private bool CanSave() => !string.IsNullOrWhiteSpace(TableName);
    }
}
