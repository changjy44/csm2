using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap.Store;

public static class StoreWriter
{
    internal static StoreGeometry CaptureGeometry(Geometry geometry)
    {
        var wkid = geometry.SpatialReference?.Wkid ?? 0;
        if (wkid == 0) throw new InvalidDataException("Cannot save a graphic without a spatial reference ID.");
        return geometry switch
        {
            MapPoint point => new StorePoint(wkid, Position(point)),
            Polyline line => new StorePolyline(wkid, Parts(line)),
            Polygon polygon => new StorePolygon(wkid, Parts(polygon)),
            _ => throw new InvalidDataException($"Unsupported geometry: {geometry.GeometryType}.")
        };
    }

    public static StoreGeometry Capture(Graphic graphic, GraphicStyles? source = null)
    {
        var item = CaptureGeometry(graphic.Geometry ?? throw new InvalidDataException("Missing graphic geometry."));
        var symbol = graphic.Symbol ?? throw new InvalidDataException("Missing graphic symbol.");
        var preset = GraphicStyleViewModel.PresetFor(graphic);
        var metadata = source?.SymbolStyles;
        if (preset != null)
            metadata = new SymbolStyles(metadata?.Name == preset.Name ? metadata.ID : 0, preset.Category, preset.Name);
        var styles = new GraphicStyles(CaptureBasic(symbol, source?.BasicStyles), metadata)
        {
            IsSnapshot = true
        };
        return item with { Styles = styles };
    }

    private static BasicStyles CaptureBasic(Symbol symbol, BasicStyles? source)
    {
        static double Points(double dips) => Math.Round(dips / StoreSymbols.DipsPerPoint, 2, MidpointRounding.AwayFromZero);
        LineStyle Stroke(Color color, double width) =>
            new(StoreSymbols.Encode(color, source?.BasicLineStyles?.ColorCode), Points(width), source?.BasicLineStyles?.Style);
        FillStyle Fill(Color color, double? size = null, double angle = 0) =>
            new(StoreSymbols.Encode(color, source?.BasicFillStyles?.ColorCode),
                size.HasValue ? Points(size.Value) : source?.BasicFillStyles?.Size,
                source?.BasicFillStyles?.Style, angle) { Alpha = color.A == 255 ? null : color.A };
        var type = source?.Objectype;
        return symbol switch
        {
            TextSymbol t => new(null, Fill(t.Color, t.Size, -t.Angle), t.Text, type),
            SimpleMarkerSymbol m => new(m.Outline is { } o ? Stroke(o.Color, o.Width) : null,
                Fill(m.Color, m.Size, -m.Angle), null, type),
            MultilayerPointSymbol p => new(null, Fill(p.Color, p.Size, p.Angle), null, type),
            LineSymbol line => new(Stroke(line.Color, line.Width), null, null, type),
            MultilayerPolylineSymbol line => new(Stroke(line.Color, LineWidths.Get(line)), null, null, type),
            SimpleFillSymbol or MultilayerPolygonSymbol => new(
                Stroke(PolygonColors.OutlineColor(symbol), PolygonOutline.Width(symbol)),
                Fill(PolygonColors.FillColor(symbol)), null, type),
            _ => throw new InvalidDataException($"Unsupported symbol: {symbol.GetType().Name}.")
        };
    }

    private static Coordinate Position(MapPoint point) => new(point.X, point.Y);

    private static StoreSegment[][] Parts(Multipart shape) =>
        shape.Parts.Select(part =>
        {
            var segments = part.Select(CaptureSegment).ToArray();
            return shape is Polygon ? StorePolygon.TrimClosingLines(segments) : segments;
        }).ToArray();

    private static StoreSegment CaptureSegment(Segment segment)
    {
        var from = Position(segment.StartPoint);
        var to = Position(segment.EndPoint);
        return segment switch
        {
            LineSegment => new Straight(from, to),
            CubicBezierSegment c => new Cubic(from, to, Position(c.ControlPoint1), Position(c.ControlPoint2)),
            EllipticArcSegment a => new Arc(from, Math.Abs(Math.Abs(a.CentralAngle) - Math.Tau) < 1e-12 ? from : to,
                Position(a.CenterPoint), a.RotationAngle, a.MinorMajorRatio, a.IsCounterClockwise,
                Math.Abs(a.CentralAngle) <= Math.PI),
            _ => throw new InvalidDataException($"Unsupported segment: {segment.GetType().Name}.")
        };
    }

    public static Task WriteAsync(string path, StoreGeometry[] items) =>
        WriteFileAsync(path, new StoreReader.StoreFile(items.Select(item =>
            new StoreReader.Element(item, item.Styles)).ToArray()));

    internal static async Task WriteFileAsync(string path, StoreReader.StoreFile file)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, useAsync: true))
                await JsonSerializer.SerializeAsync(stream, file, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                })
                    .ConfigureAwait(false);
            // Only replace the previous snapshot once the entire file is closed.
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
