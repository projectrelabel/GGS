using Avalonia.Controls;

namespace Ggs.App.Views;

public sealed partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
        First.SelectionChanged += (_, _) => Page.Offset = default; // each version is read from its top
    }
}
