using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap.Store;

public static class StoreGraphics
{
    public static async Task<GraphicsOverlay> CreateOverlayAsync(StoreGeometry[] items, string stylePath) =>
        await CreateOverlayAsync(items, await MobileStyleCatalog.OpenAsync(stylePath));

    internal static async Task<GraphicsOverlay> CreateOverlayAsync(StoreGeometry[] items, MobileStyleCatalog catalog)
    {
        var overlay = new GraphicsOverlay { Id = "Store" };
        for (int i = 0; i < items.Length; i++)
        {
            var geometry = Convert(items[i]);
            var styles = items[i].Styles;
            var (symbol, preset) = await catalog.CreateAsync(geometry, styles);
            if (preset != null && styles is { IsSnapshot: true, BasicStyles: { } basic })
                StoreSymbols.ApplyOverrides(symbol, basic);
            var graphic = new Graphic(geometry, symbol)
            {
                ZIndex = geometry switch { MapPoint when symbol is TextSymbol => 4, MapPoint => 3, Polyline => 2, _ => 1 }
            };
            if (preset != null) GraphicStyleViewModel.RememberPreset(graphic, preset);
            graphic.Attributes["StoreIndex"] = i;
            if (styles?.SymbolStyles is { } source)
            {
                graphic.Attributes["SymbolID"] = source.ID;
                if (source.Name != null) graphic.Attributes["SymbolName"] = source.Name;
                if (source.Category != null) graphic.Attributes["SymbolCategory"] = source.Category;
            }
            if (styles?.BasicStyles?.Objectype is int type) graphic.Attributes["Objectype"] = type;
            overlay.Graphics.Add(graphic);
        }
        return overlay;
    }

    public static Geometry Convert(StoreGeometry item)
    {
        var sr = SpatialReference.Create(item.Wkid);
        MapPoint Point(Coordinate p) => new(p.X, p.Y, sr);
        Segment SegmentOf(StoreSegment segment) => segment switch
        {
            Straight s => new LineSegment(Point(s.From), Point(s.To), sr),
            Cubic c => new CubicBezierSegment(Point(c.From), Point(c.Control1),
                Point(c.Control2), Point(c.To), sr),
            Arc a => ArcSegment(a, sr),
            _ => throw new NotSupportedException()
        };
        Segment[] Part(StoreSegment[] segments) => segments.Select(SegmentOf).ToArray();

        return item switch
        {
            StorePoint p => Point(p.Position),
            StorePolyline l => new Polyline(l.Paths.Select(Part), sr),
            StorePolygon p => new Polygon(p.Rings.Select(Part), sr),
            _ => throw new NotSupportedException()
        };
    }

    private static EllipticArcSegment ArcSegment(Arc arc, SpatialReference sr)
    {
        // Undo the ellipse rotation and scale the minor axis to recover the radius.
        var dx = arc.From.X - arc.Center.X;
        var dy = arc.From.Y - arc.Center.Y;
        var (sin, cos) = Math.SinCos(arc.Rotation);
        var x = dx * cos + dy * sin;
        var y = (dy * cos - dx * sin) / arc.Ratio;
        var radius = Math.Sqrt(x * x + y * y);
        if (!(arc.Ratio > 0 && arc.Ratio <= 1 && radius > 0 && double.IsFinite(radius)))
            throw new InvalidDataException("Invalid ellipse axes.");

        if (arc.From == arc.To)
        {
            // Coincident endpoints require a signed full revolution.
            return new EllipticArcSegment(new MapPoint(arc.Center.X, arc.Center.Y, sr),
                arc.Rotation, radius, arc.Ratio, Math.Atan2(y, x),
                arc.CounterClockwise ? Math.Tau : -Math.Tau, sr);
        }

        return new EllipticArcSegment(new MapPoint(arc.From.X, arc.From.Y, sr),
            new MapPoint(arc.To.X, arc.To.Y, sr), arc.Rotation, arc.Minor,
            arc.CounterClockwise, radius, arc.Ratio, sr);
    }
}

