using ControlDeck.Deck;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace ControlDeck.Editor;

public sealed partial class EditorView : UserControl
{
    private const string ActionDrag = "ControlDeck.Action";
    private const string KeyDrag = "ControlDeck.Key";

    public EditorView() => InitializeComponent();

    private void DragAction(UIElement sender, DragStartingEventArgs e)
    {
        if (sender is not Button { DataContext: ActionItem item }) { e.Cancel = true; return; }
        e.Data.Properties[ActionDrag] = item.Definition.Id;
        e.AllowedOperations = DataPackageOperation.Copy;
    }

    private void DragKey(UIElement sender, DragStartingEventArgs e)
    {
        if (sender is not Button { DataContext: TileViewModel tile }) { e.Cancel = true; return; }
        e.Data.Properties[KeyDrag] = tile.Index;
        e.AllowedOperations = DataPackageOperation.Move;
    }

    private void KeyDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = e.DataView.Properties.ContainsKey(ActionDrag) ? DataPackageOperation.Copy :
            e.DataView.Properties.ContainsKey(KeyDrag) ? DataPackageOperation.Move : DataPackageOperation.None;
        e.Handled = true;
    }

    private void KeyDrop(object sender, DragEventArgs e)
    {
        if (DataContext is not EditorViewModel model || sender is not Button { DataContext: TileViewModel target }) return;
        if (e.DataView.Properties.TryGetValue(ActionDrag, out var item) && item is string id && ActionCatalog.Find(id) is { } action)
            model.Assign(target.Index, action);
        else if (e.DataView.Properties.TryGetValue(KeyDrag, out var key) && key is int from && from is >= 0 and < 15)
            model.Move(from, target.Index);
        KeyDragOver(sender, e);
    }
}
