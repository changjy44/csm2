using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace SingaporeMap.Store;

// These records describe the source geometry independently of the rendering SDK.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Type")]
[JsonDerivedType(typeof(StorePoint), "Point")]
[JsonDerivedType(typeof(StorePolyline), "Polyline")]
[JsonDerivedType(typeof(StorePolygon), "Polygon")]
public abstract record StoreGeometry(int Wkid)
{
    [JsonIgnore]
    public GraphicStyles? Styles { get; init; }
}
public sealed record GraphicStyles(BasicStyles? BasicStyles, SymbolStyles? SymbolStyles)
{
    [JsonIgnore]
    internal bool IsSnapshot { get; init; }
}
public sealed record BasicStyles(LineStyle? BasicLineStyles, FillStyle? BasicFillStyles,
    string? Text, int? Objectype);
public sealed record LineStyle(int? ColorCode, double? Width, JsonElement? Style);
public sealed record FillStyle(int? ColorCode, double? Size, JsonElement? Style, double Angle)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte? Alpha { get; init; }
}
public sealed record SymbolStyles(int ID, string? Category, string? Name);
public sealed record StorePoint(int Wkid, Coordinate Position) : StoreGeometry(Wkid);
public sealed record StorePolyline(int Wkid, StoreSegment[][] Paths) : StoreGeometry(Wkid);
public sealed record StorePolygon(int Wkid, StoreSegment[][] Rings) : StoreGeometry(Wkid)
{
    // Runtime can append an implicit edge to a ring which is already closed.
    // Older snapshots may have accumulated one zero-length line per save.
    internal static StoreSegment[] TrimClosingLines(StoreSegment[] ring)
    {
        int count = ring.Length;
        while (count > 1 && ring[count - 1] is Straight last &&
               last.From == last.To && last.To == ring[0].From)
            count--;
        return count == ring.Length ? ring : ring[..count];
    }
}

public readonly record struct Coordinate(double X, double Y);
[JsonPolymorphic(TypeDiscriminatorPropertyName = "Type")]
[JsonDerivedType(typeof(Straight), "Straight")]
[JsonDerivedType(typeof(Cubic), "Cubic")]
[JsonDerivedType(typeof(Arc), "Arc")]
public abstract record StoreSegment(Coordinate From, Coordinate To);
public sealed record Straight(Coordinate From, Coordinate To) : StoreSegment(From, To);
public sealed record Cubic(Coordinate From, Coordinate To, Coordinate Control1, Coordinate Control2)
    : StoreSegment(From, To);
public sealed record Arc(Coordinate From, Coordinate To, Coordinate Center, double Rotation,
    double Ratio, bool CounterClockwise, bool Minor) : StoreSegment(From, To);

public static class StoreReader
{
    internal sealed record StoreFile(Element[] DataElements);
    internal sealed record Element(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StoreGeometry? Geometry,
        GraphicStyles? GraphicStyles,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? XmlSerialData = null);
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    // Debug and Release should share the solution's snapshot. A published or
    // standalone copy uses the data files shipped alongside its executable.
    internal static string ResolveDirectory(string appDirectory)
    {
        for (var folder = new DirectoryInfo(appDirectory); folder != null; folder = folder.Parent)
        {
            if (folder.Name.Equals("publish", StringComparison.OrdinalIgnoreCase)) break;
            if (!folder.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                folder.Parent is not { Parent: { } solution } project) continue;
            if (File.Exists(Path.Combine(project.FullName, "SingaporeMap.csproj")) &&
                File.Exists(Path.Combine(solution.FullName, "store.json")))
                return solution.FullName;
        }
        return appDirectory;
    }

    public static async Task<StoreGeometry[]> ReadStartupAsync(string directory)
    {
        var path = Path.Combine(directory, "local.json");
        if (File.Exists(path))
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(json) && json.Trim() is not ("[]" or "{}" or "null"))
            {
                var local = Read(json, path);
                if (local.Length > 0) return local;
            }
        }
        return await ReadAsync(Path.Combine(directory, "store.json")).ConfigureAwait(false);
    }

    public static async Task<StoreGeometry[]> ReadAsync(string path) =>
        Read(await File.ReadAllTextAsync(path).ConfigureAwait(false), path);

    internal static Element[] ReadElements(string json, string path)
    {
        StoreFile? file;
        try { file = JsonSerializer.Deserialize<StoreFile>(json); }
        catch (JsonException ex) { throw new InvalidDataException($"Cannot read {path}: {ex.Message}", ex); }
        if (file?.DataElements is null) throw new InvalidDataException($"Missing DataElements in {path}.");

        return file.DataElements;
    }

    private static StoreGeometry[] Read(string json, string path) =>
        ReadElements(json, path).Select((element, index) =>
        {
            try
            {
                var geometry = element.Geometry ?? Parse(XElement.Parse(element.XmlSerialData
                    ?? throw new InvalidDataException("Missing geometry.")));
                if (element.Geometry is StorePolygon polygon)
                    geometry = polygon with { Rings = polygon.Rings.Select(StorePolygon.TrimClosingLines).ToArray() };
                var snapshot = element.Geometry != null ||
                    Path.GetFileName(path).Equals("local.json", StringComparison.OrdinalIgnoreCase);
                return geometry with { Styles = element.GraphicStyles is { } styles
                    ? styles with { IsSnapshot = snapshot } : null };
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"{path} DataElements[{index}]: {ex.Message}", ex);
            }
        }).ToArray();

    private static XElement Required(this XElement parent, string name) =>
        parent.Element(name) ?? throw new InvalidDataException($"Missing {name} in {parent.Name}.");

    private static Coordinate Position(XElement point) =>
        new((double)point.Required("X"), (double)point.Required("Y"));

    internal static StoreGeometry Parse(XElement root)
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
