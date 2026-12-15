using System;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class EllipseSketch
{
    private MapPoint? start;
    private readonly Graphic preview = new();
    public GraphicsOverlay Overlay { get; } = new() { Id = "EllipseSketch" };

    public void Start(MapPoint corner) => start = corner;

    public Polygon? Update(MapPoint? corner)
    {
        if (start == null || corner == null || start.X == corner.X || start.Y == corner.Y)
        {
            preview.Geometry = null;
            return null;
        }

        var center = new MapPoint((start.X + corner.X) / 2, (start.Y + corner.Y) / 2,
            start.SpatialReference);
        var width = Math.Abs(corner.X - start.X);
        var height = Math.Abs(corner.Y - start.Y);
        // Runtime takes the semi-major axis and the angle it makes with the x-axis.
        var major = Math.Max(width, height);
        var arc = new EllipticArcSegment(center, height > width ? Math.PI / 2 : 0,
            major / 2, Math.Min(width, height) / major, 0, -Math.Tau, start.SpatialReference);
        var shape = new Polygon(new Segment[] { arc }, start.SpatialReference);
        preview.Geometry = shape;
        if (Overlay.Graphics.Count == 0)
        {
            preview.Symbol = StoreSymbols.Create(shape, null);
            Overlay.Graphics.Add(preview);
        }
        return shape;
    }

    public void Clear()
    {
        start = null;
        Overlay.Graphics.Clear();
        preview.Geometry = null;
    }
}
