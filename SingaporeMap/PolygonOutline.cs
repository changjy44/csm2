using System.Drawing;
using System.Linq;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

internal static class PolygonOutline
{
    // Only top-level strokes form the outline. Hatch strokes belong to the fill.
    public static double Width(Symbol symbol) => symbol switch
    {
        SimpleFillSymbol fill => fill.Outline?.Width ?? 0,
        MultilayerPolygonSymbol polygon => polygon.SymbolLayers.OfType<StrokeSymbolLayer>().Where(layer => layer.IsEnabled)
            .Select(layer => layer.Width).DefaultIfEmpty().Max(),
        _ => 0
    };

    public static void SetWidth(Symbol symbol, double width)
    {
        if (symbol is SimpleFillSymbol fill)
        {
            fill.Outline ??= new SimpleLineSymbol(SimpleLineSymbolStyle.Solid, Color.Black, width);
            if (fill.Outline is SimpleLineSymbol stroke)
            {
                if (width == 0) stroke.Style = SimpleLineSymbolStyle.Null;
                else if (stroke.Style == SimpleLineSymbolStyle.Null) stroke.Style = SimpleLineSymbolStyle.Solid;
            }
            fill.Outline.Width = width;
            return;
        }

        var polygon = (MultilayerPolygonSymbol)symbol;
        var strokes = polygon.SymbolLayers.OfType<StrokeSymbolLayer>().ToArray();
        if (width == 0)
        {
            // Keep the original layer widths so restoring a border preserves its proportions.
            foreach (var stroke in strokes) stroke.IsEnabled = false;
            return;
        }
        if (strokes.Length == 0)
        {
            polygon.SymbolLayers.Add(new SolidStrokeSymbolLayer(width, Color.Black));
            return;
        }
        var largest = strokes.Max(layer => layer.Width);
        foreach (var stroke in strokes)
        {
            stroke.Width = largest > 0 ? width * stroke.Width / largest : width;
            stroke.IsEnabled = true;
        }
    }
}
