using System;
using System.Drawing;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal static class StoreSymbols
{
    // ArcObjects OLE_COLOR stores red in the low byte. The high byte contains flags.
    internal static int? Encode(Color color, int? original) => color.IsEmpty ? null :
        ((original ?? 0x02000000) & unchecked((int)0xff000000)) |
        color.R | (color.G << 8) | (color.B << 16);

    private static Color Decode(int? code, Color fallback, byte? alpha = null) => code is int c
        ? Color.FromArgb(alpha ?? 255, c & 255, (c >> 8) & 255, (c >> 16) & 255)
        : fallback;

    public static void ApplyOverrides(Symbol symbol, BasicStyles basic)
    {
        var fill = basic.BasicFillStyles;
        var line = basic.BasicLineStyles;
        Color Recolor(Color current, int? code) =>
            Decode(code, current, current.A == 0 ? null : current.A);
        switch (symbol)
        {
            case TextSymbol text when fill != null:
                text.Angle = -fill.Angle;
                text.Color = Decode(fill.ColorCode, text.Color, fill.Alpha);
                break;
            case MultilayerPointSymbol point when fill != null:
                point.Angle = fill.Angle;
                var marker = Decode(fill.ColorCode, point.Color, fill.Alpha);
                if (marker.A != 0 && marker.ToArgb() != point.Color.ToArgb()) point.Color = marker;
                break;
            case MultilayerPolylineSymbol polyline:
                var stroke = Recolor(polyline.Color, line?.ColorCode);
                if (stroke.ToArgb() != polyline.Color.ToArgb()) polyline.Color = stroke;
                break;
            case MultilayerPolygonSymbol polygon:
                var outline = PolygonColors.OutlineColor(polygon);
                var border = Recolor(outline, line?.ColorCode);
                if (border.ToArgb() != outline.ToArgb()) PolygonColors.SetOutlineColor(polygon, border);
                var current = PolygonColors.FillColor(polygon);
                var color = Decode(fill?.ColorCode, current, fill?.Alpha);
                if (color.A != 0 && color.ToArgb() != current.ToArgb()) PolygonColors.SetFillColor(polygon, color);
                break;
        }
    }

    internal const double DipsPerPoint = 96.0 / 72;
    private static double Dips(double? points, double fallback) =>
        points is > 0 ? points.Value * DipsPerPoint : fallback;

    public static Symbol Create(Geometry geometry, GraphicStyles? styles)
    {
        var basic = styles?.BasicStyles;
        var line = basic?.BasicLineStyles;
        var fill = basic?.BasicFillStyles;

        if (geometry is MapPoint)
        {
            // Marker angles in Runtime are clockwise. Engine uses counterclockwise.
            var angle = -(fill?.Angle ?? 0);
            if (!string.IsNullOrWhiteSpace(basic?.Text))
            {
                return new TextSymbol(basic.Text, Decode(fill?.ColorCode, Color.Black),
                    Dips(fill?.Size, 16), HorizontalAlignment.Center, VerticalAlignment.Middle)
                {
                    Angle = angle,
                    HaloColor = Color.White,
                    HaloWidth = 1.5
                };
            }

            var marker = new SimpleMarkerSymbol(SimpleMarkerSymbolStyle.Circle, Decode(fill?.ColorCode, Color.Crimson),
                Dips(fill?.Size, 12)) { Angle = angle };
            if (line != null) marker.Outline = Stroke(line, Color.Black, 1);
            else if (fill == null) marker.Outline = Stroke(null, Color.White, 2);
            return marker;
        }

        if (geometry is Polyline)
        {
            var stroke = Stroke(line, Color.FromArgb(127, 53, 226), 3);
            if (styles?.SymbolStyles?.Category == "ArrowEnd")
            {
                stroke.MarkerStyle = SimpleLineSymbolMarkerStyle.Arrow;
                stroke.MarkerPlacement = SimpleLineSymbolMarkerPlacement.End;
            }
            return stroke;
        }

        var outline = Stroke(line, Color.Teal, 2.5);
        var color = Decode(fill?.ColorCode, Color.FromArgb(85, 0, 184, 172), fill?.Alpha);
        var polygon = new SimpleFillSymbol(SimpleFillSymbolStyle.Solid, color, outline);
        if (line?.Width == 0) PolygonOutline.SetWidth(polygon, 0);
        return polygon;
    }

    private static SimpleLineSymbol Stroke(LineStyle? line, Color fallback, double width) =>
        new(SimpleLineSymbolStyle.Solid, Decode(line?.ColorCode, fallback), Dips(line?.Width, width));
}
