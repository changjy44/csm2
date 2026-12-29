using System;
using DevExpress.Mvvm;
using DevExpress.Mvvm.UI;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.UI;
using Esri.ArcGISRuntime.UI.Controls;
using SingaporeMap.Store;

namespace SingaporeMap;

// Keep the view model independent of MapView and its input events.
public sealed class TapLocationConverter : IEventArgsConverter
{
    public object? Convert(object sender, object args) => (args as GeoViewInputEventArgs)?.Location;
}

public sealed class AnnotationViewModel : ViewModelBase
{
    private enum Tool { Browse, Point, EnterText, Text, Polyline, Freehand, Circle, Polygon, Ellipse, Select }

    private readonly UndoHistory history = new();
    private readonly GraphicSelection selection;
    public GraphicSelection? Selection => Mode == Tool.Select ? selection : null;
    public DelegateCommand SelectCommand { get; }

    public PolylineSketch Sketch { get; } = new();
    public CircleSketch Circle { get; } = new();
    public EllipseSketch Ellipse { get; } = new();
    public GraphicsOverlay Overlay { get; } = new() { Id = "Annotations" };
    public DelegateCommand AddPointCommand { get; }
    public DelegateCommand AddTextCommand { get; }
    public DelegateCommand AddPolylineCommand { get; }
    public DelegateCommand DrawFreehandCommand { get; }
    public DelegateCommand DrawCircleCommand { get; }
    public DelegateCommand DrawEllipseCommand { get; }
    public DelegateCommand DrawPolygonCommand { get; }
    public DelegateCommand FinishSketchCommand { get; }
    public DelegateCommand ConfirmCommand { get; }
    public DelegateCommand CancelCommand { get; }
    public DelegateCommand<MapPoint> PlaceCommand { get; }
    public DelegateCommand UndoCommand { get; }

    public AnnotationViewModel()
    {
        selection = new GraphicSelection(history);
        SelectCommand = new DelegateCommand(() => Mode = Tool.Select);
        AddPointCommand = new DelegateCommand(() => Mode = Tool.Point);
        AddTextCommand = new DelegateCommand(() => Mode = Tool.EnterText);
        AddPolylineCommand = new DelegateCommand(() => Mode = Tool.Polyline);
        DrawFreehandCommand = new DelegateCommand(() => Mode = Tool.Freehand);
        DrawCircleCommand = new DelegateCommand(() => Mode = Tool.Circle);
        DrawEllipseCommand = new DelegateCommand(() => Mode = Tool.Ellipse);
        DrawPolygonCommand = new DelegateCommand(() => Mode = Tool.Polygon);
        FinishSketchCommand = new DelegateCommand(() =>
        {
            if (!IsDrawing) return;
            CommitSketch();
            Reset();
        });
        ConfirmCommand = new DelegateCommand(() => Mode = Tool.Text,
            () => IsEnteringText && !string.IsNullOrWhiteSpace(Label));
        CancelCommand = new DelegateCommand(Reset);
        PlaceCommand = new DelegateCommand<MapPoint>(Place);
        UndoCommand = new DelegateCommand(() =>
        {
            // Finish or cancel a drag before undoing anything else.
            if (selection.IsDragging) return;
            history.Undo();
            selection.Refresh();
        }, () => history.CanUndo && Mode is (Tool.Browse or Tool.Select));
        history.Changed += (_, _) => UndoCommand.RaiseCanExecuteChanged();
    }

    private Tool mode;
    private Tool Mode
    {
        get => mode;
        set
        {
            mode = value;
            RaisePropertyChanged(nameof(Selection));
            RaisePropertyChanged(nameof(IsEnteringText));
            RaisePropertyChanged(nameof(IsPlacing));
            RaisePropertyChanged(nameof(IsDrawing));
            RaisePropertyChanged(nameof(IsFreehand));
            RaisePropertyChanged(nameof(UsesDrag));
            RaisePropertyChanged(nameof(IsDrawingCircle));
            RaisePropertyChanged(nameof(Instruction));
            ConfirmCommand.RaiseCanExecuteChanged();
            UndoCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsEnteringText => Mode == Tool.EnterText;
    public bool IsDrawing => Mode is Tool.Polyline or Tool.Polygon;
    public bool IsFreehand => Mode == Tool.Freehand;
    public bool IsDrawingCircle => Mode == Tool.Circle;
    public bool UsesDrag => IsFreehand || Mode == Tool.Ellipse;
    public bool IsPlacing => Mode is not (Tool.Browse or Tool.EnterText);
    public string Instruction => Mode switch
    {
        Tool.Select => "Double-click a graphic to edit its style. Drag the round handle to rotate. Drag empty space to box-select. Drag a selection to move it. Press Delete to remove it. Esc exits.",
        Tool.Ellipse => "Drag from one corner to the opposite corner. Release to finish the ellipse. Esc to discard.",
        Tool.Circle when Circle.HasCenter => "Move the mouse to set the radius. Left-click to finish or press Esc to cancel.",
        Tool.Circle => "Left-click the center of the circle. Press Esc to cancel.",
        Tool.Polyline => "Left-click to add vertices. Right-click to finish. Esc to discard.",
        Tool.Polygon => "Left-click to add at least three corners. Right-click to close the polygon. Esc to discard.",
        Tool.Freehand => "Freehand   |   Hold the left mouse button and drag to draw. Release to finish a stroke. Esc cancels the current stroke and exits.",
        Tool.Text => $"Click the map to place “{Label.Trim()}”",
        _ => "Click the map to place a point"
    };

    public string Label
    {
        get => GetValue<string>() ?? string.Empty;
        set
        {
            SetValue(value);
            ConfirmCommand.RaiseCanExecuteChanged();
        }
    }

    private void AddGraphic(Geometry geometry, GraphicStyles? style = null) =>
        history.Add(Overlay, new Graphic(geometry, StoreSymbols.Create(geometry, style)));

    private void Place(MapPoint? location)
    {
        if (Mode is not (Tool.Point or Tool.Text) || location == null) return;
        var style = Mode == Tool.Text
            ? new GraphicStyles(new BasicStyles(null, null, Label.Trim(), 9), null)
            : null;
        AddGraphic(location, style);
        Reset();
    }

    public void PlaceCirclePoint(MapPoint point)
    {
        if (!IsDrawingCircle) return;
        if (!Circle.HasCenter)
        {
            Circle.Start(point);
            RaisePropertyChanged(nameof(Instruction));
            return;
        }

        // Use the click location even if no mouse-move event arrived at that position.
        if (Circle.Update(point) is not { } polygon) return;
        AddGraphic(polygon);
        Reset();
    }

    public void AddVertex(MapPoint point) => Sketch.AddVertex(point, polygon: Mode == Tool.Polygon);

    public void MoveCursor(MapPoint? point) => Sketch.MoveCursor(point, polygon: Mode == Tool.Polygon);

    private void CommitSketch()
    {
        Geometry? geometry = Mode == Tool.Polygon ? Sketch.CreatePolygon() : Sketch.CompletedLine;
        if (geometry != null)
            AddGraphic(geometry);
    }

    public void FinishStroke()
    {
        if (!IsFreehand) return;
        CommitSketch();
        Sketch.Clear();
    }

    public void BeginDrag(MapPoint point)
    {
        if (Mode == Tool.Ellipse) Ellipse.Start(point);
        else if (IsFreehand) Sketch.AddVertex(point, freehand: true);
    }

    public void UpdateDrag(MapPoint? point, bool final)
    {
        if (IsFreehand)
        {
            if (point != null) Sketch.AddVertex(point, freehand: true);
            if (final) FinishStroke();
            return;
        }

        if (Mode != Tool.Ellipse) return;
        var polygon = Ellipse.Update(point);
        if (!final) return;
        if (polygon != null)
            AddGraphic(polygon);
        Reset();
    }

    private void Reset()
    {
        selection.Clear();
        Ellipse.Clear();
        Circle.Clear();
        Sketch.Clear();
        Mode = Tool.Browse;
        Label = string.Empty;
    }
}
