using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class PolylineSketch
{
    private readonly List<MapPoint> vertices = new();
    private readonly Graphic area = new()
    {
        ZIndex = 0,
        Symbol = new SimpleFillSymbol(SimpleFillSymbolStyle.Solid, Color.FromArgb(85, 0, 184, 172), null)
    };
    private readonly Graphic fixedSegments = new() { ZIndex = 1 };
    private readonly Graphic preview = new()
    {
        ZIndex = 1,
        Symbol = new SimpleLineSymbol(SimpleLineSymbolStyle.Dash, Color.BlueViolet, 3)
    };
    private readonly Graphic handles = new()
    {
        ZIndex = 2,
        Symbol = new SimpleMarkerSymbol(SimpleMarkerSymbolStyle.Circle, Color.BlueViolet, 9)
        {
            Outline = new SimpleLineSymbol(SimpleLineSymbolStyle.Solid, Color.White, 2)
        }
    };

    public GraphicsOverlay Overlay { get; } = new() { Id = "PolylineSketch" };
    public Polyline? CompletedLine => fixedSegments.Geometry as Polyline;

    public Polygon? CreatePolygon()
    {
        if (vertices.Count < 3) return null;
        // Normalize ring orientation and remove degenerate parts before committing.
        var ring = GeometryEngine.Simplify(new Polygon(vertices)) as Polygon;
        return ring is { IsEmpty: false } ? ring : null;
    }

    public void AddVertex(MapPoint point, bool freehand = false, bool polygon = false)
    {
        if (vertices.Count > 0 && SamePosition(vertices[^1], point)) return;
        vertices.Add(point);
        if (!freehand)
        {
            HidePreview();
            handles.Geometry = new Multipoint(vertices);
            if (vertices.Count == 1) Overlay.Graphics.Add(handles);
        }
        if (vertices.Count == 1) return;

        var line = new Polyline(vertices);
        fixedSegments.Geometry = line;
        if (vertices.Count == 2)
        {
            fixedSegments.Symbol = StoreSymbols.Create(line, null);
            Overlay.Graphics.Add(fixedSegments);
        }
        if (polygon) UpdatePolygon(null);
    }

    public void MoveCursor(MapPoint? point, bool polygon = false)
    {
        if (vertices.Count == 0) return;
        if (polygon && vertices.Count >= 2)
        {
            UpdatePolygon(point);
            return;
        }
        if (point == null || SamePosition(vertices[^1], point))
        {
            HidePreview();
            return;
        }

        preview.Geometry = new Polyline(new[] { vertices[^1], point });
        if (!Overlay.Graphics.Contains(preview)) Overlay.Graphics.Add(preview);
    }

    private void UpdatePolygon(MapPoint? cursor)
    {
        var first = vertices[0];
        var last = vertices[^1];
        // Keep the moving corner out of the list used by right-click completion.
        if (cursor != null && !SamePosition(cursor, last) && !SamePosition(cursor, first))
        {
            area.Geometry = new Polygon(vertices.Append(cursor));
            preview.Geometry = new Polyline(new[] { last, cursor, first });
        }
        else if (vertices.Count >= 3)
        {
            area.Geometry = new Polygon(vertices);
            preview.Geometry = SamePosition(last, first) ? null : new Polyline(new[] { last, first });
        }
        else
        {
            area.Geometry = preview.Geometry = null;
            return;
        }
        if (!Overlay.Graphics.Contains(area)) Overlay.Graphics.Add(area);
        if (!Overlay.Graphics.Contains(preview)) Overlay.Graphics.Add(preview);
    }

    private static bool SamePosition(MapPoint a, MapPoint b) => a.X == b.X && a.Y == b.Y;

    private void HidePreview() => Overlay.Graphics.Remove(preview);

    public void Clear()
    {
        Overlay.Graphics.Clear();
        vertices.Clear();
        area.Geometry = fixedSegments.Geometry = handles.Geometry = preview.Geometry = null;
    }
}
