using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace ControlDeck.Editor;

public sealed partial class EditorView : UserControl
{
    private Button? dragSource;
    private Button? dropTarget;
    private Point dragOrigin;
    private uint dragPointer;
    private bool dragging;

    public EditorView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, new PointerEventHandler(TrackDragSource), true);
        AddHandler(PointerMovedEvent, new PointerEventHandler(UpdateDrag), true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler(FinishDrag), true);
        AddHandler(PointerCanceledEvent, new PointerEventHandler(CancelDrag), true);
        AddHandler(PointerCaptureLostEvent, new PointerEventHandler(DragCaptureLost), true);
    }

    private void KeyMenuOpening(object sender, object args)
    {
        if (sender is not MenuFlyout { Target: Button { DataContext: TileViewModel tile } } menu) return;
        foreach (var item in menu.Items) item.DataContext = tile;
    }

    private void TrackDragSource(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (dragging || !point.Properties.IsLeftButtonPressed) return;
        dragSource = null;
        for (var element = e.OriginalSource as DependencyObject; element is not null && element != this;
             element = VisualTreeHelper.GetParent(element))
        {
            if (element is not Button button) continue;
            if (button.DataContext is ActionItem or TileViewModel { HasContent: true })
            {
                dragSource = button;
                dragPointer = point.PointerId;
                dragOrigin = point.Position;
            }
            return;
        }
    }

    private void UpdateDrag(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        if (dragSource is not { } source || point.PointerId != dragPointer || !point.Properties.IsLeftButtonPressed) return;
        if (!dragging)
        {
            if (Math.Abs(point.Position.X - dragOrigin.X) < 6 && Math.Abs(point.Position.Y - dragOrigin.Y) < 6) return;
            // End the button's click gesture and keep receiving move and release events outside it.
            source.ReleasePointerCapture(e.Pointer);
            if (!CapturePointer(e.Pointer)) { dragSource = null; return; }
            dragging = true;
        }

        SetDropTarget(FindDropTarget(e));
        e.Handled = true;
    }

    private Button? FindDropTarget(PointerRoutedEventArgs e) =>
        VisualTreeHelper.FindElementsInHostCoordinates(e.GetCurrentPoint(null).Position, this)
            .OfType<Button>().FirstOrDefault(button => button != dragSource && button.DataContext is TileViewModel);

    private void SetDropTarget(Button? target)
    {
        if (dropTarget == target) return;
        if (dropTarget is not null) dropTarget.Opacity = 1;
        dropTarget = target;
        if (dropTarget is not null) dropTarget.Opacity = .65;
    }

    private async void FinishDrag(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != dragPointer) return;
        var source = dragSource?.DataContext;
        var target = dragging ? FindDropTarget(e)?.DataContext as TileViewModel : null;
        dragSource = null;
        if (!dragging) return;
        dragging = false;
        SetDropTarget(null);
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;

        if (target is null || DataContext is not EditorViewModel model || model.SelectedPage?.Id != target.PageId) return;
        if (source is ActionItem item) await model.Assign(target.Index, item.Definition);
        else if (source is TileViewModel tile && tile.PageId == target.PageId) model.Move(tile.Index, target.Index);
    }

    private void CancelDrag(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != dragPointer) return;
        dragSource = null;
        dragging = false;
        SetDropTarget(null);
    }

    private void DragCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (e.OriginalSource is UIElement element && element == this) CancelDrag(sender, e);
    }
}
