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
        MultilayerPolygonSymbol polygon => polygon.SymbolLayers.OfType<StrokeSymbolLayer>()
            .Select(layer => layer.Width).DefaultIfEmpty().Max(),
        _ => 0
    };

    public static void SetWidth(Symbol symbol, double width)
    {
        if (symbol is SimpleFillSymbol fill)
        {
            fill.Outline ??= new SimpleLineSymbol(SimpleLineSymbolStyle.Solid, Color.Black, width);
            fill.Outline.Width = width;
            return;
        }

        var polygon = (MultilayerPolygonSymbol)symbol;
        var strokes = polygon.SymbolLayers.OfType<StrokeSymbolLayer>().ToArray();
        if (strokes.Length == 0)
        {
            polygon.SymbolLayers.Add(new SolidStrokeSymbolLayer(width, Color.Black));
            return;
        }
        var largest = strokes.Max(layer => layer.Width);
        foreach (var stroke in strokes)
            stroke.Width = largest > 0 ? width * stroke.Width / largest : width;
    }
}
