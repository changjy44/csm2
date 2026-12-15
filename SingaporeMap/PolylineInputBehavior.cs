using System.Windows;
using System.Windows.Input;
using DevExpress.Mvvm.UI.Interactivity;
using Esri.ArcGISRuntime.UI.Controls;

namespace SingaporeMap;

// Handle raw mouse input before ArcGIS interprets rapid clicks as a double-tap zoom.
public sealed class PolylineInputBehavior : Behavior<MapView>
{
    private bool tracking;
    private Point lastSample;

    // Escape can end the mode while the left button is still held.
    public static readonly DependencyProperty IsFreehandProperty = DependencyProperty.Register(
        nameof(IsFreehand), typeof(bool), typeof(PolylineInputBehavior),
        new PropertyMetadata(false, (sender, args) =>
        {
            if (!(bool)args.NewValue) ((PolylineInputBehavior)sender).ReleaseStroke();
        }));

    public bool IsFreehand
    {
        get => (bool)GetValue(IsFreehandProperty);
        set => SetValue(IsFreehandProperty, value);
    }

    public static readonly DependencyProperty AnnotationsProperty = DependencyProperty.Register(
        nameof(Annotations), typeof(AnnotationViewModel), typeof(PolylineInputBehavior));

    public AnnotationViewModel? Annotations
    {
        get => (AnnotationViewModel?)GetValue(AnnotationsProperty);
        set => SetValue(AnnotationsProperty, value);
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.PreviewMouseDown += OnMouseDown;
        AssociatedObject.PreviewMouseUp += OnMouseUp;
        AssociatedObject.LostMouseCapture += OnLostCapture;
        AssociatedObject.PreviewMouseMove += OnMouseMove;
        AssociatedObject.MouseLeave += OnMouseLeave;
    }

    protected override void OnDetaching()
    {
        ReleaseStroke();
        AssociatedObject.PreviewMouseDown -= OnMouseDown;
        AssociatedObject.PreviewMouseUp -= OnMouseUp;
        AssociatedObject.LostMouseCapture -= OnLostCapture;
        AssociatedObject.PreviewMouseMove -= OnMouseMove;
        AssociatedObject.MouseLeave -= OnMouseLeave;
        base.OnDetaching();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Annotations is { IsDrawingCircle: true } circle && e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            var location = AssociatedObject.ScreenToLocation(e.GetPosition(AssociatedObject));
            if (location != null) circle.PlaceCirclePoint(location);
            return;
        }
        if (IsFreehand && Annotations is { } freehand)
        {
            e.Handled = true;
            if (e.ChangedButton != MouseButton.Left || tracking) return;
            lastSample = e.GetPosition(AssociatedObject);
            var start = AssociatedObject.ScreenToLocation(lastSample);
            if (start == null || !AssociatedObject.CaptureMouse()) return;
            tracking = true;
            freehand.Sketch.AddVertex(start, freehand: true);
            return;
        }
        if (Annotations is not { IsDrawing: true } model) return;
        if (e.ChangedButton == MouseButton.Right)
        {
            e.Handled = true;
            model.FinishPolylineCommand.Execute(null);
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            var point = AssociatedObject.ScreenToLocation(e.GetPosition(AssociatedObject));
            if (point != null) model.Sketch.AddVertex(point);
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (Annotations is { IsDrawingCircle: true, Circle.HasCenter: true } circle)
        {
            circle.Circle.Update(AssociatedObject.ScreenToLocation(e.GetPosition(AssociatedObject)));
            return;
        }
        if (tracking)
        {
            e.Handled = true;
            if (e.LeftButton == MouseButtonState.Pressed) Sample(e.GetPosition(AssociatedObject));
            return;
        }
        if (Annotations is { IsDrawing: true } model)
            model.Sketch.MoveCursor(AssociatedObject.ScreenToLocation(e.GetPosition(AssociatedObject)));
    }

    private void Sample(Point position, bool final = false)
    {
        // Limit redundant samples while retaining the exact release position.
        if (!final && (position - lastSample).LengthSquared < 4) return;
        var point = AssociatedObject.ScreenToLocation(position);
        if (point == null) return;
        lastSample = position;
        Annotations?.Sketch.AddVertex(point, freehand: true);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!tracking || e.ChangedButton != MouseButton.Left) return;
        e.Handled = true;
        Sample(e.GetPosition(AssociatedObject), final: true);
        Annotations?.FinishStroke();
        ReleaseStroke();
    }

    private void ReleaseStroke()
    {
        if (!tracking) return;
        tracking = false;
        if (AssociatedObject.IsMouseCaptured) AssociatedObject.ReleaseMouseCapture();
    }

    private void OnLostCapture(object sender, MouseEventArgs e)
    {
        if (!tracking || AssociatedObject.IsMouseCaptured) return;
        tracking = false;
        Annotations?.Sketch.Clear();
    }

    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (Annotations is { IsDrawingCircle: true } circle) circle.Circle.Update(null);
        if (Annotations is { IsDrawing: true } model) model.Sketch.MoveCursor(null);
    }
}
