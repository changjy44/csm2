using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using DevExpress.Mvvm.UI.Interactivity;
using Esri.ArcGISRuntime.UI.Controls;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

public sealed class SelectionBehavior : Behavior<MapView>
{
    public static readonly DependencyProperty StyleEditorProperty = DependencyProperty.Register(
        nameof(StyleEditor), typeof(GraphicStyleViewModel), typeof(SelectionBehavior),
        new PropertyMetadata(null, (sender, args) =>
        {
            var behavior = (SelectionBehavior)sender;
            if (args.OldValue is GraphicStyleViewModel oldEditor)
                PropertyChangedEventManager.RemoveHandler(oldEditor, behavior.StyleChanged, string.Empty);
            if (args.NewValue is GraphicStyleViewModel editor)
                PropertyChangedEventManager.AddHandler(editor, behavior.StyleChanged, string.Empty);
        }));

    public GraphicStyleViewModel? StyleEditor
    {
        get => (GraphicStyleViewModel?)GetValue(StyleEditorProperty);
        set => SetValue(StyleEditorProperty, value);
    }

    private void StyleChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (frame != null && active == null) RefreshFrame();
    }

    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(
        nameof(Selection), typeof(GraphicSelection), typeof(SelectionBehavior),
        new PropertyMetadata(null, (sender, args) =>
        {
            var behavior = (SelectionBehavior)sender;
            behavior.ResetFrame();
            if (args.OldValue is GraphicSelection previous) previous.Refreshed -= behavior.ViewChanged;
            if (args.NewValue is GraphicSelection current) current.Refreshed += behavior.ViewChanged;
            behavior.ListenForKeys(args.NewValue != null);
        }));

    public GraphicSelection? Selection
    {
        get => (GraphicSelection?)GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    // Identifying a symbol is asynchronous. Retain the latest pointer position even
    // when a quick drag has already ended by the time the result arrives.
    private sealed class Gesture(Point start)
    {
        public Point Current;
        public Point Start => start;
        public Point Center;
        public Vector Diagonal;
        public bool Rotating;
        public ResizeHandle? Handle;
        public bool Dragging;
        public bool Ready;
        public bool Released;
        public bool BoxSelecting;
        public bool DoubleClick;

        // Screen Y increases downwards, so positive angles turn clockwise.
        public double? Rotation => (Current - Center).LengthSquared < 9 ? null :
            Vector.AngleBetween(Start - Center, Current - Center);

        public void Update(Point position)
        {
            Current = position;
            Dragging |= Math.Abs(position.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance
                     || Math.Abs(position.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance;
        }
    }

    public static readonly DependencyProperty UndoCommandProperty = DependencyProperty.Register(
        nameof(UndoCommand), typeof(ICommand), typeof(SelectionBehavior));

    public ICommand? UndoCommand
    {
        get => (ICommand?)GetValue(UndoCommandProperty);
        set => SetValue(UndoCommandProperty, value);
    }

    private Window? window;

    // Listen on the window because focus may be on a toolbar button or preset tile.
    private void ListenForKeys(bool listen)
    {
        if (window != null)
        {
            window.KeyDown -= KeyPressed;
            window.PreviewKeyDown -= PreviewKey;
        }
        window = listen && AssociatedObject != null ? Window.GetWindow(AssociatedObject) : null;
        if (window == null) return;
        window.KeyDown += KeyPressed;
        window.PreviewKeyDown += PreviewKey;
    }

    // Style fields would otherwise consume Ctrl+Z for their own separate text history.
    private void PreviewKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control ||
            e.InputSource != PresentationSource.FromVisual(AssociatedObject)) return;
        e.Handled = true;
        if (UndoCommand?.CanExecute(null) == true) UndoCommand.Execute(null);
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None || Selection is not { } selection) return;
        // Delete edits the text while typing in a style field.
        if (Keyboard.FocusedElement is TextBoxBase) return;
        // Ignore keys bubbling up from an open color popup.
        if (e.InputSource != PresentationSource.FromVisual(AssociatedObject)) return;
        if (!selection.Delete()) return;
        e.Handled = true;
        // Also abandon a pending identify, which could reselect a deleted graphic.
        ResetFrame();
    }

    private Gesture? active;
    private SelectionFrame? frame;
    private AdornerLayer? layer;

    private void ResetFrame()
    {
        Stop();
        if (frame == null) return;
        layer?.Remove(frame);
        frame = null;
        layer = null;
        AssociatedObject.ClearValue(FrameworkElement.CursorProperty);
    }

    private void RefreshFrame()
    {
        if (frame == null && Selection != null)
        {
            layer = AdornerLayer.GetAdornerLayer(AssociatedObject);
            if (layer == null) return;
            frame = new SelectionFrame(AssociatedObject);
            layer.Add(frame);
        }
        Rect? box = active is { BoxSelecting: true, Dragging: true, Released: false } drag
            ? new Rect(drag.Start, drag.Current) : null;
        frame?.Refresh(Selection, box);
    }

    private void ViewChanged(object? sender, EventArgs e) => RefreshFrame();

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.PreviewMouseLeftButtonDown += Press;
        AssociatedObject.PreviewMouseMove += Move;
        AssociatedObject.PreviewMouseLeftButtonUp += Release;
        AssociatedObject.LostMouseCapture += LostCapture;
        AssociatedObject.ViewpointChanged += ViewChanged;
        AssociatedObject.SizeChanged += ViewChanged;
    }

    protected override void OnDetaching()
    {
        ResetFrame();
        ListenForKeys(false);
        AssociatedObject.ViewpointChanged -= ViewChanged;
        AssociatedObject.SizeChanged -= ViewChanged;
        AssociatedObject.PreviewMouseLeftButtonDown -= Press;
        AssociatedObject.PreviewMouseMove -= Move;
        AssociatedObject.PreviewMouseLeftButtonUp -= Release;
        AssociatedObject.LostMouseCapture -= LostCapture;
        base.OnDetaching();
    }

    private async void Press(object sender, MouseButtonEventArgs e)
    {
        if (Selection is not { } selection) return;
        e.Handled = true;
        var view = AssociatedObject;
        // Leave any style field so the Delete key applies to the map selection.
        // Clear focus first because an emptied size field refuses to give it up.
        Keyboard.ClearFocus();
        view.Focus();
        var position = e.GetPosition(view);
        var origin = view.ScreenToLocation(position);
        if (origin == null || !view.CaptureMouse()) return;
        var gesture = active = new Gesture(position) { DoubleClick = e.ClickCount == 2 };
        gesture.Update(position);
        try
        {
            if (frame?.HitsRotation(position) == true)
            {
                gesture.Center = frame.Center;
                gesture.Rotating = true;
                selection.BeginRotation();
                gesture.Ready = true;
                view.Cursor = Cursors.Hand;
                return;
            }
            if (frame?.Hit(position) is { } handle)
            {
                gesture.Handle = handle;
                gesture.Center = frame.Center;
                gesture.Diagonal = frame.HandleDirection(handle);
                selection.BeginResize(origin);
                gesture.Ready = true;
                return;
            }
            var hits = await view.IdentifyGraphicsOverlaysAsync(position, 6, false);
            if (active != gesture) return;
            var candidates = hits.SelectMany(result => result.Graphics)
                .Where(g => g.GraphicsOverlay != null).ToList(); // Undo may have removed one meanwhile.
            var hit = candidates.FirstOrDefault(g => selection.Group.Contains(g)) ?? candidates.FirstOrDefault();
            gesture.BoxSelecting = hit == null;
            selection.Begin(hit, origin);
            gesture.Ready = true;
            Apply(gesture);
        }
        catch (Exception ex)
        {
            if (active != gesture) return;
            Trace.TraceWarning("Graphic selection failed: {0}", ex.Message);
            Stop();
        }
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (Selection == null) return;
        if (active == null && frame != null)
            AssociatedObject.Cursor = frame.CursorAt(e.GetPosition(AssociatedObject));
        if (active is not { Released: false } gesture) return;
        e.Handled = true;
        gesture.Update(e.GetPosition(AssociatedObject));
        Apply(gesture);
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (active is not { } gesture) return;
        e.Handled = true;
        gesture.Update(e.GetPosition(AssociatedObject));
        gesture.Released = true;
        AssociatedObject.ReleaseMouseCapture();
        Apply(gesture);
    }

    private void Apply(Gesture gesture)
    {
        if (!gesture.Ready || Selection is not { } selection) return;
        if (gesture.Rotating)
        {
            if (gesture.Rotation is double angle) selection.Rotate(angle);
        }
        else if (gesture.BoxSelecting && gesture.Dragging)
        {
            if (gesture.Released)
            {
                RefreshFrame();
                if (frame != null && AssociatedObject.GraphicsOverlays is { } overlays)
                {
                    var box = new Rect(gesture.Start, gesture.Current);
                    var enclosed = overlays
                        .Where(o => o.IsVisible && o.Id is "Store" or "Annotations")
                        .SelectMany(o => o.Graphics)
                        .Where(g => g.IsVisible && box.Contains(frame.ScreenBounds(g)));
                    selection.SelectArea(enclosed);
                }
            }
        }
        else if (gesture.Dragging && AssociatedObject.ScreenToLocation(gesture.Current) is { } point)
        {
            if (gesture.Handle is not { } handle) selection.Move(point);
            else if (selection.Selected?.Symbol is SimpleMarkerSymbol or MultilayerPointSymbol)
            {
                // Project onto the selected diagonal, keeping the opposite corner fixed.
                var diagonal = gesture.Diagonal;
                var delta = Vector.Multiply(gesture.Current - gesture.Start, diagonal) / 2;
                selection.ResizeMarker(delta, shift =>
                    AssociatedObject.ScreenToLocation(gesture.Center + diagonal * shift));
            }
            else selection.ResizeShape(point, handle.X, -handle.Y);
        }
        RefreshFrame();
        if (!gesture.Released) return;
        selection.End();
        // Docking the panel resizes the map, so open it only after the final release.
        if (gesture is { DoubleClick: true, Dragging: false, Rotating: false }) selection.OpenEditor();
        if (gesture.Rotating) AssociatedObject.ClearValue(FrameworkElement.CursorProperty);
        active = null;
    }

    private void LostCapture(object sender, MouseEventArgs e)
    {
        if (active is { Released: false } && !AssociatedObject.IsMouseCaptured) Stop();
    }

    private void Stop()
    {
        if (active == null) return;
        active = null;
        Selection?.End(cancel: true);
        frame?.Refresh(Selection);
        if (AssociatedObject.IsMouseCaptured) AssociatedObject.ReleaseMouseCapture();
    }
}
