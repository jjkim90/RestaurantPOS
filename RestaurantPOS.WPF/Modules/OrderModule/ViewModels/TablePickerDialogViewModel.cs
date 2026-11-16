using RestaurantPOS.Core.Enums;
using RestaurantPOS.WPF.Infrastructure.Dialogs;

namespace RestaurantPOS.WPF.Modules.OrderModule.ViewModels
{
    /// <summary>고를 수 있는 테이블 하나.</summary>
    public sealed record TablePickerItem(int TableId, int SpaceId, string TableName, TableStatus Status)
    {
        public bool IsAvailable => Status == TableStatus.Available;
        public bool IsOccupied => Status == TableStatus.Occupied;

        /// <summary>빈 테이블은 이동, 사용 중인 테이블은 합석으로 고를 수 있다. 예약·정리 중은 고를 수 없다.</summary>
        public bool IsSelectable => IsAvailable || IsOccupied;

        public string StatusText => Status switch
        {
            TableStatus.Available => "빈 테이블",
            TableStatus.Occupied => "사용중 · 합석",
            TableStatus.Reserved => "예약됨",
            TableStatus.Cleaning => "정리중",
            _ => "사용 불가"
        };
    }

    /// <summary>홀 하나와 그 안의 테이블.</summary>
    public sealed record TablePickerGroup(string SpaceName, IReadOnlyList<TablePickerItem> Tables);

    /// <summary>
    /// 주문을 옮길 테이블을 홀별로 고르는 창. 고른 <see cref="TablePickerItem"/>으로 닫히고, 닫기를 누르면 null이다.
    /// </summary>
    public sealed class TablePickerDialogViewModel : BindableBase, IDialogContent
    {
        public TablePickerDialogViewModel(string title, string hint, IEnumerable<TablePickerGroup> groups)
        {
            Title = title;
            Hint = hint;
            Groups = groups.Where(g => g.Tables.Count > 0).ToList();
            SelectCommand = new DelegateCommand<TablePickerItem>(item =>
            {
                if (item is { IsSelectable: true })
                {
                    CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(item));
                }
            });
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title { get; }
        public string Hint { get; }
        public IReadOnlyList<TablePickerGroup> Groups { get; }

        /// <summary>고를 수 있는 테이블이 하나도 없으면 안내만 보여 준다.</summary>
        public bool HasSelectableTable => Groups.Any(g => g.Tables.Any(t => t.IsSelectable));

        public DelegateCommand<TablePickerItem> SelectCommand { get; }
        public DelegateCommand CancelCommand { get; }
    }
}
