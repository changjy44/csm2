using System;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class GraphicSelection
{
    public Graphic? Selected { get; private set; }
    private Geometry? original;
    private MapPoint? anchor;
    private double? originalSize;

    public void Begin(Graphic? hit, MapPoint location)
    {
        Clear();
        if (hit?.Geometry is not { } geometry) return;
        anchor = InReference(location, geometry.SpatialReference);
        original = geometry;
        Selected = hit;
        hit.IsSelected = true;
    }

    public void Move(MapPoint location)
    {
        if (Selected == null || original == null || anchor == null) return;
        var current = InReference(location, original.SpatialReference);
        // Translate from the original grab point on each frame to avoid accumulated drift.
        Selected.Geometry = GeometryEngine.Move(original, current.X - anchor.X, current.Y - anchor.Y);
    }

    public void BeginResize(MapPoint location)
    {
        if (Selected?.Geometry is not { } geometry || Selected.Symbol is TextSymbol) return;
        original = geometry;
        anchor = InReference(location, geometry.SpatialReference);
        originalSize = (Selected.Symbol as SimpleMarkerSymbol)?.Size;
    }

    // The handle signs are in map coordinates (positive x right, positive y up).
    public void ResizeShape(MapPoint location, int x, int y)
    {
        if (Selected == null || original is not Multipart shape || anchor == null) return;
        var bounds = shape.Extent;
        var current = InReference(location, shape.SpatialReference);
        var fixedPoint = new MapPoint(x > 0 ? bounds.XMin : bounds.XMax,
            y > 0 ? bounds.YMin : bounds.YMax, shape.SpatialReference);
        // A side handle leaves the other axis untouched. Avoid collapsing a ring to a line.
        var dx = current.X - anchor.X;
        var dy = current.Y - anchor.Y;
        var width = Math.Max(bounds.Width * 0.001, bounds.Width + x * dx);
        var height = Math.Max(bounds.Height * 0.001, bounds.Height + y * dy);
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            Selected.Geometry = GeometryEngine.Scale(shape, width / bounds.Width, height / bounds.Height, fixedPoint);
            return;
        }

        // Scaling a zero span cannot open it up. Map the original line onto the
        // new diagonal, pivoting around the endpoint opposite the dragged handle.
        var length = Math.Max(bounds.Width, bounds.Height);
        if (length == 0) return;
        var horizontal = bounds.Height == 0;
        var along = horizontal ? width : height;
        var across = horizontal ? (y == 0 ? 0 : dy) : (x == 0 ? 0 : dx);
        var direction = (horizontal ? x : y) > 0 ? 1 : -1;
        var angle = Math.Atan2(across * direction, along) * 180 / Math.PI;
        var scale = Math.Sqrt(along * along + across * across) / length;
        var stretched = GeometryEngine.Scale(shape, scale, scale, fixedPoint);
        Selected.Geometry = GeometryEngine.Rotate(stretched, horizontal ? angle : -angle, fixedPoint);
    }

    public void ResizeMarker(double sizeDelta, Func<double, MapPoint?> shiftedCenter)
    {
        if (Selected?.Symbol is not SimpleMarkerSymbol marker || originalSize is not double size ||
            original is not MapPoint point) return;
        var newSize = Math.Max(4, size + sizeDelta);
        if (shiftedCenter((newSize - size) / 2) is not { } center) return;
        marker.Size = newSize;
        Selected.Geometry = InReference(center, point.SpatialReference);
    }

    public void End(bool cancel = false)
    {
        if (cancel && Selected != null && original != null) Selected.Geometry = original;
        if (cancel && originalSize is double size && Selected?.Symbol is SimpleMarkerSymbol marker)
            marker.Size = size;
        originalSize = null;
        original = null;
        anchor = null;
    }

    public void Clear()
    {
        End(cancel: true);
        if (Selected != null) Selected.IsSelected = false;
        Selected = null;
    }

    private static MapPoint InReference(MapPoint point, SpatialReference? sr) =>
        sr == null || sr.Equals(point.SpatialReference)
            ? point : (MapPoint)GeometryEngine.Project(point, sr);
}
