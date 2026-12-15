using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using DevExpress.Mvvm.UI.Interactivity;
using Esri.ArcGISRuntime.UI.Controls;

namespace SingaporeMap;

public sealed class SelectionBehavior : Behavior<MapView>
{
    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(
        nameof(Selection), typeof(GraphicSelection), typeof(SelectionBehavior),
        new PropertyMetadata(null, (sender, _) => ((SelectionBehavior)sender).Stop()));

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
        public bool Dragging;
        public bool Ready;
        public bool Released;

        public void Update(Point position)
        {
            Current = position;
            Dragging |= Math.Abs(position.X - start.X) >= SystemParameters.MinimumHorizontalDragDistance
                     || Math.Abs(position.Y - start.Y) >= SystemParameters.MinimumVerticalDragDistance;
        }
    }

    private Gesture? active;

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.PreviewMouseLeftButtonDown += Press;
        AssociatedObject.PreviewMouseMove += Move;
        AssociatedObject.PreviewMouseLeftButtonUp += Release;
        AssociatedObject.LostMouseCapture += LostCapture;
    }

    protected override void OnDetaching()
    {
        Stop();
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
        var position = e.GetPosition(view);
        var origin = view.ScreenToLocation(position);
        if (origin == null || !view.CaptureMouse()) return;
        var gesture = active = new Gesture(position);
        gesture.Update(position);
        try
        {
            var hits = await view.IdentifyGraphicsOverlaysAsync(position, 6, false, 1);
            if (active != gesture) return;
            selection.Begin(hits.SelectMany(result => result.Graphics).FirstOrDefault(), origin);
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
        if (gesture.Dragging && AssociatedObject.ScreenToLocation(gesture.Current) is { } point)
            selection.Move(point);
        if (!gesture.Released) return;
        selection.End();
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
        if (AssociatedObject.IsMouseCaptured) AssociatedObject.ReleaseMouseCapture();
    }
}
