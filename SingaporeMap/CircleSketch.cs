using System;
using System.Drawing;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class CircleSketch
{
    private readonly Graphic disk = new() { ZIndex = 0 };
    private readonly Graphic radius = new()
    {
        ZIndex = 1,
        Symbol = new SimpleLineSymbol(SimpleLineSymbolStyle.Dash, Color.DarkSlateBlue, 2)
    };
    private readonly Graphic center = new()
    {
        ZIndex = 2,
        Symbol = new SimpleMarkerSymbol(SimpleMarkerSymbolStyle.Circle, Color.Teal, 10)
        {
            Outline = new SimpleLineSymbol(SimpleLineSymbolStyle.Solid, Color.White, 2)
        }
    };

    public GraphicsOverlay Overlay { get; } = new() { Id = "CircleSketch" };
    public bool HasCenter => center.Geometry is MapPoint;

    public void Start(MapPoint point)
    {
        center.Geometry = point;
        Overlay.Graphics.Add(center);
    }

    public Polygon? Update(MapPoint? edge)
    {
        if (center.Geometry is not MapPoint origin) return null;
        if (edge == null || (edge.X == origin.X && edge.Y == origin.Y))
        {
            disk.Geometry = radius.Geometry = null;
            return null;
        }

        // Both locations use the map projection, so the circle passes through the cursor.
        var length = GeometryEngine.Distance(origin, edge);
        var arc = EllipticArcSegment.CreateCircularEllipticArc(origin, length, 0, -Math.Tau,
            origin.SpatialReference);
        var polygon = new Polygon(new Segment[] { arc }, origin.SpatialReference);
        disk.Geometry = polygon;
        radius.Geometry = new Polyline(new[] { origin, edge });
        if (!Overlay.Graphics.Contains(disk))
        {
            disk.Symbol = StoreSymbols.Create(polygon, null);
            Overlay.Graphics.Add(disk);
            Overlay.Graphics.Add(radius);
        }
        return polygon;
    }

    public void Clear()
    {
        Overlay.Graphics.Clear();
        center.Geometry = disk.Geometry = radius.Geometry = null;
    }
}
