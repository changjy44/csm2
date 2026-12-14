using System;
using System.Drawing;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal static class StoreSymbols
{
    // ArcObjects OLE_COLOR stores red in the low byte. The high byte contains flags.
    private static Color Decode(int? code, Color fallback) => code is int c
        ? Color.FromArgb(c & 255, (c >> 8) & 255, (c >> 16) & 255)
        : fallback;

    private static double Dips(double? points, double fallback) =>
        points is > 0 ? points.Value * 96 / 72 : fallback;

    public static Symbol Create(Geometry geometry, GraphicStyles? styles)
    {
        var basic = styles?.BasicStyles;
        var line = basic?.BasicLineStyles;
        var fill = basic?.BasicFillStyles;
        var source = styles?.SymbolStyles;
        var name = source?.Name?.Trim().ToLowerInvariant();

        if (geometry is MapPoint)
        {
            // Marker angles in Runtime are clockwise. Engine uses counterclockwise.
            var angle = -(fill?.Angle ?? 0);
            if (!string.IsNullOrWhiteSpace(basic?.Text))
            {
                var label = new TextSymbol(basic.Text, Decode(fill?.ColorCode, Color.Black),
                    Dips(fill?.Size, 16), HorizontalAlignment.Center, VerticalAlignment.Middle)
                {
                    Angle = angle,
                    HaloColor = Color.White,
                    HaloWidth = 1.5
                };
                if (name == "country 1") label.FontFamily = "Times New Roman";
                return label;
            }

            var shape = name == "square 2" ? SimpleMarkerSymbolStyle.Square : SimpleMarkerSymbolStyle.Circle;
            var marker = new SimpleMarkerSymbol(shape, Decode(fill?.ColorCode, Color.Crimson),
                Dips(fill?.Size, 12)) { Angle = angle };
            if (line != null) marker.Outline = Stroke(line, Color.Black, 1);
            else if (fill == null) marker.Outline = Stroke(null, Color.White, 2);
            return marker;
        }

        if (geometry is Polyline)
        {
            var stroke = Stroke(line, Color.FromArgb(127, 53, 226), 3);
            if (name == "arrow at end" || source?.Category == "ArrowEnd")
            {
                stroke.MarkerStyle = SimpleLineSymbolMarkerStyle.Arrow;
                stroke.MarkerPlacement = SimpleLineSymbolMarkerPlacement.End;
            }
            return stroke;
        }

        var outline = Stroke(line, Color.Teal, 2.5);
        var color = Decode(fill?.ColorCode, Color.FromArgb(85, 0, 184, 172));
        return name switch
        {
            "hollow" => new SimpleFillSymbol(SimpleFillSymbolStyle.Null, Color.Transparent, outline),
            "10% crosshatch" => Crosshatch(color, outline, fill?.Angle ?? 0),
            _ => new SimpleFillSymbol(SimpleFillSymbolStyle.Solid, color, outline)
        };
    }

    private static SimpleLineSymbol Stroke(LineStyle? line, Color fallback, double width) =>
        new(SimpleLineSymbolStyle.Solid, Decode(line?.ColorCode, fallback), Dips(line?.Width, width));

    private static MultilayerPolygonSymbol Crosshatch(Color ink, SimpleLineSymbol border, double angle)
    {
        // Two perpendicular sets of strokes each cover 5% of the area before overlap.
        const double spacing = 12;
        HatchFillSymbolLayer Hatch(double degrees) => new(
            new MultilayerPolylineSymbol([new SolidStrokeSymbolLayer(spacing * 0.05, ink)]),
            degrees) { Separation = spacing };

        return new MultilayerPolygonSymbol([
            Hatch(angle + 45), Hatch(angle + 135),
            new SolidStrokeSymbolLayer(border.Width, border.Color)
        ]);
    }
}
