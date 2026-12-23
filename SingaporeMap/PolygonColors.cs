using System.Drawing;
using System.Linq;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

internal static class PolygonColors
{
    public static Color OutlineColor(Symbol symbol) => symbol is SimpleFillSymbol fill ? fill.Outline?.Color ?? Color.Empty :
        ((MultilayerPolygonSymbol)symbol).SymbolLayers.OfType<SolidStrokeSymbolLayer>().LastOrDefault()?.Color ?? Color.Empty;

    public static void SetOutlineColor(Symbol symbol, Color value)
    {
        if (symbol is SimpleFillSymbol fill)
        {
            fill.Outline ??= new SimpleLineSymbol(SimpleLineSymbolStyle.Null, value, 0);
            fill.Outline.Color = value;
            return;
        }

        var layers = ((MultilayerPolygonSymbol)symbol).SymbolLayers;
        if (!layers.OfType<SolidStrokeSymbolLayer>().Any())
            layers.Add(new SolidStrokeSymbolLayer(1, value) { IsEnabled = false });
        else
            foreach (var stroke in layers.OfType<SolidStrokeSymbolLayer>())
                stroke.Color = value;
    }

    public static Color FillColor(Symbol symbol)
    {
        if (symbol is SimpleFillSymbol fill) return fill.Color;
        var polygon = (MultilayerPolygonSymbol)symbol;
        // Mixed patterns may have no consensus color. Show their solid base.
        var color = polygon.Color;
        return color.A != 0 ? color :
            polygon.SymbolLayers.OfType<SolidFillSymbolLayer>().FirstOrDefault()?.Color ?? color;
    }

    public static void SetFillColor(Symbol symbol, Color color)
    {
        if (symbol is SimpleFillSymbol fill)
        {
            if (fill.Style == SimpleFillSymbolStyle.Null) fill.Style = SimpleFillSymbolStyle.Solid;
            fill.Color = color;
            return;
        }

        var polygon = (MultilayerPolygonSymbol)symbol;
        if (polygon.SymbolLayers.All(layer => layer is StrokeSymbolLayer))
        {
            // Runtime draws layer zero underneath the existing outline.
            polygon.SymbolLayers.Insert(0, new SolidFillSymbolLayer(color));
        }
        else polygon.Color = color;
    }
}
