using System.Windows;
using System.Windows.Input;
using DevExpress.Mvvm.UI.Interactivity;
using Esri.ArcGISRuntime.UI.Controls;

namespace SingaporeMap;

// Handle raw mouse input before ArcGIS interprets rapid clicks as a double-tap zoom.
public sealed class PolylineInputBehavior : Behavior<MapView>
{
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
        AssociatedObject.PreviewMouseMove += OnMouseMove;
        AssociatedObject.MouseLeave += OnMouseLeave;
    }

    protected override void OnDetaching()
    {
        AssociatedObject.PreviewMouseDown -= OnMouseDown;
        AssociatedObject.PreviewMouseMove -= OnMouseMove;
        AssociatedObject.MouseLeave -= OnMouseLeave;
        base.OnDetaching();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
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
        if (Annotations is { IsDrawing: true } model)
            model.Sketch.MoveCursor(AssociatedObject.ScreenToLocation(e.GetPosition(AssociatedObject)));
    }

    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (Annotations is { IsDrawing: true } model) model.Sketch.MoveCursor(null);
    }
}
