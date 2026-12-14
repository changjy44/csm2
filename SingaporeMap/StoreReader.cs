using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace SingaporeMap.Store;

// These records describe the source geometry independently of the rendering SDK.
public abstract record StoreGeometry(int Wkid)
{
    public GraphicStyles? Styles { get; init; }
}
public sealed record GraphicStyles(BasicStyles? BasicStyles, SymbolStyles? SymbolStyles);
public sealed record BasicStyles(LineStyle? BasicLineStyles, FillStyle? BasicFillStyles,
    string? Text, int? Objectype);
public sealed record LineStyle(int? ColorCode, double? Width, JsonElement? Style);
public sealed record FillStyle(int? ColorCode, double? Size, JsonElement? Style, double Angle);
public sealed record SymbolStyles(int ID, string? Category, string? Name);
public sealed record StorePoint(int Wkid, Coordinate Position) : StoreGeometry(Wkid);
public sealed record StorePolyline(int Wkid, StoreSegment[][] Paths) : StoreGeometry(Wkid);
public sealed record StorePolygon(int Wkid, StoreSegment[][] Rings) : StoreGeometry(Wkid);

public readonly record struct Coordinate(double X, double Y);
public abstract record StoreSegment(Coordinate From, Coordinate To);
public sealed record Straight(Coordinate From, Coordinate To) : StoreSegment(From, To);
public sealed record Cubic(Coordinate From, Coordinate To, Coordinate Control1, Coordinate Control2)
    : StoreSegment(From, To);
public sealed record Arc(Coordinate From, Coordinate To, Coordinate Center, double Rotation,
    double Ratio, bool CounterClockwise, bool Minor) : StoreSegment(From, To);

public static class StoreReader
{
    private sealed record StoreFile(Element[] DataElements);
    private sealed record Element(string XmlSerialData, GraphicStyles? GraphicStyles);
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public static async Task<StoreGeometry[]> ReadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<StoreFile>(stream).ConfigureAwait(false);
        if (file?.DataElements is null) throw new InvalidDataException("Missing DataElements in store.json.");

        return file.DataElements.Select((element, index) =>
        {
            try
            {
                return Parse(XElement.Parse(element.XmlSerialData)) with { Styles = element.GraphicStyles };
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"store.json DataElements[{index}]: {ex.Message}", ex);
            }
        }).ToArray();
    }

    private static XElement Required(this XElement parent, string name) =>
        parent.Element(name) ?? throw new InvalidDataException($"Missing {name} in {parent.Name}.");

    private static Coordinate Position(XElement point) =>
        new((double)point.Required("X"), (double)point.Required("Y"));

    private static StoreGeometry Parse(XElement root)
    {
        var reference = root.Required("SpatialReference");
        int wkid = (int)(reference.Element("LatestWKID") ?? reference.Required("WKID"));
        return root.Name.LocalName switch
        {
            "PointN" => new StorePoint(wkid, Position(root)),
            "PolygonN" => new StorePolygon(wkid, Parts(root, "Ring")),
            "PolylineN" => new StorePolyline(wkid, Parts(root, "Path")),
            _ => throw new InvalidDataException($"Unsupported geometry {root.Name}.")
        };
    }

    private static StoreSegment[][] Parts(XElement root, string name)
    {
        var parts = root.Required(name + "Array").Elements(name).Select(ReadPart).ToArray();
        if (parts.Length == 0 || parts.Any(p => p.Length == 0))
            throw new InvalidDataException($"Empty {name} geometry.");
        return parts;
    }

    private static StoreSegment[] ReadPart(XElement part)
    {
        if (part.Element("PointArray") is { } array)
        {
            var points = array.Elements("Point").Select(Position).ToArray();
            return points.Zip(points.Skip(1), (a, b) => new Straight(a, b)).ToArray();
        }
        return part.Required("SegmentArray").Elements("Segment").Select(ReadSegment).ToArray();
    }

    private static StoreSegment ReadSegment(XElement segment)
    {
        var from = Position(segment.Required("FromPoint"));
        var to = Position(segment.Required("ToPoint"));
        var type = segment.Attribute(Xsi + "type")?.Value.Split(':')[^1];
        switch (type)
        {
            case "Line":
            case "CircularArc" when (bool?)segment.Element("IsLine") == true:
                return new Straight(from, to);
            case "BezierCurve":
                var controls = segment.Required("ControlPointArray").Elements("Point").Select(Position).ToArray();
                if ((int)segment.Required("Degree") != 3 || controls.Length != 2)
                    throw new InvalidDataException("Expected a cubic Bezier with two controls.");
                return new Cubic(from, to, controls[0], controls[1]);
            case "CircularArc":
            case "EllipticArc":
                bool circle = type == "CircularArc";
                return new Arc(from, to, Position(segment.Required("CenterPoint")),
                    circle ? 0 : (double)segment.Required("Rotation"),
                    circle ? 1 : (double)segment.Required("MinorMajorRatio"),
                    (bool)segment.Required("IsCounterClockwise"), (bool)segment.Required("IsMinor"));
            default:
                throw new InvalidDataException($"Unsupported segment type '{type}'.");
        }
    }
}
