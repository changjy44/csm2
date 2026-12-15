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
    private enum Tool { Browse, Point, EnterText, Text, Polyline, Freehand }

    public PolylineSketch Sketch { get; } = new();
    public GraphicsOverlay Overlay { get; } = new() { Id = "Annotations" };
    public DelegateCommand AddPointCommand { get; }
    public DelegateCommand AddTextCommand { get; }
    public DelegateCommand AddPolylineCommand { get; }
    public DelegateCommand DrawFreehandCommand { get; }
    public DelegateCommand FinishPolylineCommand { get; }
    public DelegateCommand ConfirmCommand { get; }
    public DelegateCommand CancelCommand { get; }
    public DelegateCommand<MapPoint> PlaceCommand { get; }
    public DelegateCommand UndoCommand { get; }

    public AnnotationViewModel()
    {
        AddPointCommand = new DelegateCommand(() => Mode = Tool.Point);
        AddTextCommand = new DelegateCommand(() => Mode = Tool.EnterText);
        AddPolylineCommand = new DelegateCommand(() => Mode = Tool.Polyline);
        DrawFreehandCommand = new DelegateCommand(() => Mode = Tool.Freehand);
        FinishPolylineCommand = new DelegateCommand(() =>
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
            Overlay.Graphics.RemoveAt(Overlay.Graphics.Count - 1);
            Reset();
        }, () => Overlay.Graphics.Count > 0);
    }

    private Tool mode;
    private Tool Mode
    {
        get => mode;
        set
        {
            mode = value;
            RaisePropertyChanged(nameof(IsEnteringText));
            RaisePropertyChanged(nameof(IsPlacing));
            RaisePropertyChanged(nameof(IsDrawing));
            RaisePropertyChanged(nameof(IsFreehand));
            RaisePropertyChanged(nameof(Instruction));
            ConfirmCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsEnteringText => Mode == Tool.EnterText;
    public bool IsDrawing => Mode == Tool.Polyline;
    public bool IsFreehand => Mode == Tool.Freehand;
    public bool IsPlacing => IsDrawing || IsFreehand || Mode is Tool.Point or Tool.Text;
    public string Instruction => Mode switch
    {
        Tool.Polyline => "Left-click to add vertices. Right-click to finish. Esc to discard.",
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

    private void Place(MapPoint? location)
    {
        if (Mode is not (Tool.Point or Tool.Text) || location == null) return;
        var style = Mode == Tool.Text
            ? new GraphicStyles(new BasicStyles(null, null, Label.Trim(), 9), null)
            : null;
        Overlay.Graphics.Add(new Graphic(location, StoreSymbols.Create(location, style)));
        Reset();
    }

    private void CommitSketch()
    {
        if (Sketch.CompletedLine is { } line)
            Overlay.Graphics.Add(new Graphic(line, StoreSymbols.Create(line, null)));
    }

    public void FinishStroke()
    {
        if (!IsFreehand) return;
        CommitSketch();
        Sketch.Clear();
        UndoCommand.RaiseCanExecuteChanged();
    }

    private void Reset()
    {
        Sketch.Clear();
        Mode = Tool.Browse;
        Label = string.Empty;
        UndoCommand.RaiseCanExecuteChanged();
    }
}
