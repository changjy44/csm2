using System.Collections.Generic;
using System.Drawing;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class PolylineSketch
{
    private readonly List<MapPoint> vertices = new();
    private readonly Graphic fixedSegments = new() { ZIndex = 0 };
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

    public void AddVertex(MapPoint point, bool freehand = false)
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
    }

    // Only the last leg changes on mouse move. Never append the cursor to the fixed vertices.
    public void MoveCursor(MapPoint? point)
    {
        if (vertices.Count == 0) return;
        if (point == null || SamePosition(vertices[^1], point))
        {
            HidePreview();
            return;
        }

        preview.Geometry = new Polyline(new[] { vertices[^1], point });
        if (!Overlay.Graphics.Contains(preview)) Overlay.Graphics.Add(preview);
    }

    private static bool SamePosition(MapPoint a, MapPoint b) => a.X == b.X && a.Y == b.Y;

    private void HidePreview() => Overlay.Graphics.Remove(preview);

    public void Clear()
    {
        Overlay.Graphics.Clear();
        vertices.Clear();
        fixedSegments.Geometry = handles.Geometry = preview.Geometry = null;
    }
}
