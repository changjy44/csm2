using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class GraphicSelection : BindableBase
{
    // A box selection is move-only even when just one graphic was enclosed.
    private readonly List<Graphic> group = new();
    private readonly List<(Graphic Graphic, Geometry Original, MapPoint Anchor)> groupDrag = new();
    public IReadOnlyList<Graphic> Group => group;
    public Graphic? Selected { get; private set; }
    public GraphicStyleViewModel? StyleEditor
    {
        get => GetValue<GraphicStyleViewModel?>();
        private set => SetValue(value);
    }
    public PointStyleViewModel? PointStyle => StyleEditor as PointStyleViewModel;
    private Geometry? original;
    private MapPoint? anchor;
    private double? originalSize;
    private double? originalAngle;
    private MapPoint? rotationCenter;
    private ShapeFrame? resizeFrame;

    // A transformed geometry's extent alone cannot tell us which edge was on top.
    private sealed class Orientation { public double Degrees; }
    private static readonly ConditionalWeakTable<Graphic, Orientation> orientations = new();

    private static double RotationOf(Graphic graphic) =>
        orientations.TryGetValue(graphic, out var orientation) ? orientation.Degrees : 0;

    private static void RestoreRotation(Graphic graphic, double degrees) =>
        orientations.GetOrCreateValue(graphic).Degrees = degrees;

    internal sealed record ShapeFrame(Multipart Local, MapPoint Pivot, double Degrees)
    {
        public Geometry ToMap(Geometry geometry) =>
            Degrees == 0 ? geometry : GeometryEngine.Rotate(geometry, -Degrees, Pivot);
        public MapPoint ToLocal(MapPoint point) =>
            Degrees == 0 ? point : (MapPoint)GeometryEngine.Rotate(point, Degrees, Pivot);
    }

    internal ShapeFrame? CurrentFrame
    {
        get
        {
            if (Selected?.Geometry is not Multipart shape) return null;
            var degrees = RotationOf(Selected);
            var pivot = shape.Extent.GetCenter();
            var local = degrees == 0 ? shape : (Multipart)GeometryEngine.Rotate(shape, degrees, pivot);
            return new ShapeFrame(local, pivot, degrees);
        }
    }

    public void SelectArea(IEnumerable<Graphic> graphics)
    {
        Clear();
        foreach (var graphic in graphics)
        {
            graphic.IsSelected = true;
            group.Add(graphic);
        }
    }

    public void Begin(Graphic? hit, MapPoint location)
    {
        if (hit != null && group.Contains(hit))
        {
            End();
            foreach (var graphic in group)
            {
                if (graphic.Geometry is { } shape)
                    groupDrag.Add((graphic, shape, InReference(location, shape.SpatialReference)));
            }
            return;
        }
        ClearSelection();
        if (hit?.Geometry is not { } geometry) return;
        anchor = InReference(location, geometry.SpatialReference);
        original = geometry;
        Selected = hit;
        hit.IsSelected = true;
    }

    public void Move(MapPoint location)
    {
        foreach (var (graphic, shape, start) in groupDrag)
        {
            var target = InReference(location, shape.SpatialReference);
            graphic.Geometry = GeometryEngine.Move(shape, target.X - start.X, target.Y - start.Y);
        }
        if (Selected == null || original == null || anchor == null) return;
        var current = InReference(location, original.SpatialReference);
        // Translate from the original grab point on each frame to avoid accumulated drift.
        Selected.Geometry = GeometryEngine.Move(original, current.X - anchor.X, current.Y - anchor.Y);
    }

    public void BeginRotation()
    {
        original = Selected?.Geometry;
        if (Selected?.Symbol is MarkerSymbol marker)
            originalAngle = marker.Angle;
        else if (Selected?.Symbol is MultilayerPointSymbol point)
            originalAngle = -point.Angle; // Multilayer point angles increase counterclockwise.
        else if (CurrentFrame is { } frame)
        {
            originalAngle = frame.Degrees;
            rotationCenter = (MapPoint)frame.ToMap(frame.Local.Extent.GetCenter());
        }
    }

    public void Rotate(double clockwiseDegrees)
    {
        if (Selected == null || original == null || originalAngle is not double start) return;
        var angle = (start + clockwiseDegrees) % 360;
        if (Selected.Symbol is MarkerSymbol marker)
            marker.Angle = angle;
        else if (Selected.Symbol is MultilayerPointSymbol point)
            point.Angle = -angle;
        else if (rotationCenter != null)
        {
            // GeometryEngine uses positive counterclockwise angles.
            Selected.Geometry = clockwiseDegrees == 0 ? original :
                GeometryEngine.Rotate(original, -clockwiseDegrees, rotationCenter);
            RestoreRotation(Selected, angle);
        }
    }

    public void BeginResize(MapPoint location)
    {
        if (Selected?.Geometry is not { } geometry || Selected.Symbol is TextSymbol) return;
        original = geometry;
        anchor = InReference(location, geometry.SpatialReference);
        originalSize = PointStyle?.SizeInDips;
        resizeFrame = CurrentFrame;
        if (resizeFrame != null) anchor = resizeFrame.ToLocal(anchor);
    }

    // The handle signs are in map coordinates (positive x right, positive y up).
    public void ResizeShape(MapPoint location, int x, int y)
    {
        if (Selected == null || resizeFrame == null || anchor == null) return;
        var shape = resizeFrame.Local;
        var bounds = shape.Extent;
        var current = resizeFrame.ToLocal(InReference(location, shape.SpatialReference));
        var fixedPoint = new MapPoint(x > 0 ? bounds.XMin : bounds.XMax,
            y > 0 ? bounds.YMin : bounds.YMax, shape.SpatialReference);
        // A side handle leaves the other axis untouched. Avoid collapsing a ring to a line.
        var dx = current.X - anchor.X;
        var dy = current.Y - anchor.Y;
        var width = Math.Max(bounds.Width * 0.001, bounds.Width + x * dx);
        var height = Math.Max(bounds.Height * 0.001, bounds.Height + y * dy);
        var length = Math.Max(bounds.Width, bounds.Height);
        // Ignore rounding residuals when undoing the rotation of a straight line.
        var tolerance = length * 1e-9;
        if (bounds.Width > tolerance && bounds.Height > tolerance)
        {
            var scaled = GeometryEngine.Scale(shape, width / bounds.Width, height / bounds.Height, fixedPoint);
            Selected.Geometry = resizeFrame.ToMap(scaled);
            return;
        }

        // Scaling a zero span cannot open it up. Map the original line onto the
        // new diagonal, pivoting around the endpoint opposite the dragged handle.
        if (length == 0) return;
        var horizontal = bounds.Height <= tolerance;
        var along = horizontal ? width : height;
        var across = horizontal ? (y == 0 ? 0 : dy) : (x == 0 ? 0 : dx);
        var direction = (horizontal ? x : y) > 0 ? 1 : -1;
        var angle = Math.Atan2(across * direction, along) * 180 / Math.PI;
        var scale = Math.Sqrt(along * along + across * across) / length;
        var stretched = GeometryEngine.Scale(shape, scale, scale, fixedPoint);
        Selected.Geometry = resizeFrame.ToMap(GeometryEngine.Rotate(stretched, horizontal ? angle : -angle, fixedPoint));
    }

    public void ResizeMarker(double sizeDelta, Func<double, MapPoint?> shiftedCenter)
    {
        if (Selected == null || PointStyle == null || originalSize is not double size ||
            original is not MapPoint point) return;
        var newSize = GraphicStyleViewModel.RoundSizeInDips(Math.Max(4, size + sizeDelta));
        if (shiftedCenter((newSize - size) / 2) is not { } center) return;
        PointStyle.SizeInDips = newSize;
        Selected.Geometry = InReference(center, point.SpatialReference);
    }

    public void End(bool cancel = false)
    {
        if (cancel)
            foreach (var (graphic, shape, _) in groupDrag) graphic.Geometry = shape;
        groupDrag.Clear();
        if (cancel && originalAngle != null) Rotate(0);
        if (cancel && Selected != null && original != null) Selected.Geometry = original;
        if (cancel && originalSize is double size && PointStyle != null) PointStyle.SizeInDips = size;
        rotationCenter = null;
        originalAngle = null;
        resizeFrame = null;
        originalSize = null;
        original = null;
        anchor = null;

        // Docking the editor changes the map viewport. Wait until the drag is
        // finished so every pointer location uses the same screen coordinates.
        if (StyleEditor?.Graphic == Selected) return;
        StyleEditor = (Selected?.Geometry, Selected?.Symbol) switch
        {
            (MapPoint, TextSymbol text) => new TextStyleViewModel(Selected, text),
            (MapPoint, SimpleMarkerSymbol or MultilayerPointSymbol) => new PointStyleViewModel(Selected),
            (Polyline, LineSymbol or MultilayerPolylineSymbol) => new LineStyleViewModel(Selected),
            (Polygon, SimpleFillSymbol or MultilayerPolygonSymbol) => new PolygonStyleViewModel(Selected),
            _ => null
        };
    }

    public void Clear()
    {
        ClearSelection();
        StyleEditor = null;
    }

    public bool Delete()
    {
        Graphic[] doomed = Selected != null ? [Selected] : group.ToArray();
        if (doomed.Length == 0) return false;
        // Deselect first so an unfinished drag is cancelled and the style editor closes.
        Clear();
        // Imported graphics and drawings live in different overlays.
        foreach (var graphic in doomed) graphic.GraphicsOverlay?.Graphics.Remove(graphic);
        return true;
    }

    private void ClearSelection()
    {
        End(cancel: true);
        foreach (var graphic in group) graphic.IsSelected = false;
        group.Clear();
        if (Selected != null) Selected.IsSelected = false;
        Selected = null;
    }

    private static MapPoint InReference(MapPoint point, SpatialReference? sr) =>
        sr == null || sr.Equals(point.SpatialReference)
            ? point : (MapPoint)GeometryEngine.Project(point, sr);
}
