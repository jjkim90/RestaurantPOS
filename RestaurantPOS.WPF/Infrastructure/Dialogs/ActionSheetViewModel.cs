using Wpf.Ui.Controls;

namespace RestaurantPOS.WPF.Infrastructure.Dialogs
{
    /// <summary>동작 고르기 창의 한 줄.</summary>
    public sealed class ActionSheetItem
    {
        public ActionSheetItem(string key, string title, string description, SymbolRegular symbol, bool isDestructive = false)
        {
            Key = key;
            Title = title;
            Description = description;
            Symbol = symbol;
            IsDestructive = isDestructive;
        }

        /// <summary>창이 닫힐 때 돌려주는 값.</summary>
        public string Key { get; }

        public string Title { get; }
        public string Description { get; }
        public SymbolRegular Symbol { get; }
        public bool IsDestructive { get; }
    }

    /// <summary>
    /// 자주 쓰지 않는 동작을 큰 버튼 목록으로 보여 주는 창("더보기"). 고른 동작의 Key로 닫히고, 닫기를 누르면 null이다.
    /// </summary>
    public sealed class ActionSheetViewModel : BindableBase, IDialogContent
    {
        public ActionSheetViewModel(string title, IEnumerable<ActionSheetItem> actions)
        {
            Title = title;
            Actions = actions.ToList();
            SelectCommand = new DelegateCommand<ActionSheetItem>(
                item => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(item?.Key)));
            CancelCommand = new DelegateCommand(() => CloseRequested?.Invoke(this, new DialogCloseRequestedEventArgs(null)));
        }

        public event EventHandler<DialogCloseRequestedEventArgs>? CloseRequested;

        public string Title { get; }
        public IReadOnlyList<ActionSheetItem> Actions { get; }
        public DelegateCommand<ActionSheetItem> SelectCommand { get; }
        public DelegateCommand CancelCommand { get; }
    }
}
