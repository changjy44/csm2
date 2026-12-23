using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using Esri.ArcGISRuntime.Geometry;

namespace SingaporeMap.Store;

public sealed class StoreXmlConverter
{
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private readonly Dictionary<int, XElement> references = new();

    internal void AddReference(int wkid, XElement reference) => references.TryAdd(wkid, reference);

    public string ToXml(StoreGeometry item)
    {
        if (item.Wkid <= 0) throw new InvalidDataException("Missing spatial reference ID.");
        var geometry = StoreGraphics.Convert(item);
        if (geometry.IsEmpty) throw new InvalidDataException("Cannot publish an empty geometry.");
        var root = item switch
        {
            StorePoint p => Point("PointN", p.Position),
            StorePolyline l => Multipart("PolylineN", "Path", l.Paths, geometry.Extent!),
            StorePolygon p => Multipart("PolygonN", "Ring", p.Rings, geometry.Extent!),
            _ => throw new InvalidDataException("Unsupported store geometry.")
        };
        root.Add(new XAttribute(XNamespace.Xmlns + "xsi", Xsi),
            new XAttribute(XNamespace.Xmlns + "xs", "http://www.w3.org/2001/XMLSchema"),
            new XAttribute(XNamespace.Xmlns + "typens", "http://www.esri.com/schemas/ArcGIS/10.8"));
        if (!references.TryGetValue(item.Wkid, out var reference))
        {
            var sr = geometry.SpatialReference!;
            reference = new XElement("SpatialReference",
                Type(sr.IsGeographic ? "GeographicCoordinateSystem" : "ProjectedCoordinateSystem"),
                string.IsNullOrEmpty(sr.WkText) ? null : new XElement("WKT", sr.WkText),
                Number("XYTolerance", sr.Tolerance), new XElement("HighPrecision", true),
                new XElement("WKID", item.Wkid), new XElement("LatestWKID", item.Wkid));
            references.Add(item.Wkid, reference);
        }
        root.Add(reference);

        // ArcGIS Engine uses single-quoted attributes and entity-escaped WKT quotes.
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using (var writer = new XmlTextWriter(text) { QuoteChar = '\'' })
            root.WriteTo(writer);
        return text.ToString().Replace("\"", "&quot;");
    }

    private static XAttribute Type(string name) => new(Xsi + "type", "typens:" + name);
    private static XElement Number(string name, double value) =>
        new(name, value.ToString("g17", CultureInfo.InvariantCulture));
    private static XElement Point(string name, Coordinate p) =>
        new(name, Type("PointN"), Number("X", p.X), Number("Y", p.Y));

    private static XElement Multipart(string root, string part, StoreSegment[][] parts, Envelope extent) =>
        new(root, Type(root), new XElement("HasID", false), new XElement("HasZ", false), new XElement("HasM", false),
            new XElement("Extent", Type("EnvelopeN"), Number("XMin", extent.XMin), Number("YMin", extent.YMin),
                Number("XMax", extent.XMax), Number("YMax", extent.YMax)),
            new XElement(part + "Array", Type("ArrayOf" + part), parts.Select(segments =>
                new XElement(part, Type(part), Part(segments)))));

    private static XElement Part(StoreSegment[] segments)
    {
        if (segments.Length == 0 || segments.Zip(segments.Skip(1)).Any(pair => pair.First.To != pair.Second.From))
            throw new InvalidDataException("Empty or disconnected path or ring.");
        if (segments.All(s => s is Straight))
            return new XElement("PointArray", Type("ArrayOfPoint"), Point("Point", segments[0].From),
                segments.Select(s => Point("Point", s.To)));
        return new XElement("SegmentArray", Type("ArrayOfSegment"), segments.Select(Segment));
    }

    private static XElement Segment(StoreSegment segment)
    {
        var type = segment switch
        {
            Straight => "Line",
            Cubic => "BezierCurve",
            Arc { Ratio: 1, Rotation: 0 } => "CircularArc",
            Arc => "EllipticArc",
            _ => throw new InvalidDataException("Unsupported segment.")
        };
        var xml = new XElement("Segment", Type(type), Point("FromPoint", segment.From), Point("ToPoint", segment.To));
        if (segment is Cubic cubic)
            xml.Add(new XElement("Degree", 3), new XElement("ControlPointArray", Type("ArrayOfPoint"),
                Point("Point", cubic.Control1), Point("Point", cubic.Control2)));
        if (segment is Arc arc)
        {
            bool circle = type == "CircularArc";
            if (!circle) xml.Add(new XElement("EllipseStd", false));
            xml.Add(Point("CenterPoint", arc.Center));
            if (!circle) xml.Add(Number("Rotation", arc.Rotation), Number("MinorMajorRatio", arc.Ratio));
            xml.Add(new XElement("IsCounterClockwise", arc.CounterClockwise), new XElement("IsMinor", arc.Minor));
            if (circle) xml.Add(new XElement("IsLine", false));
        }
        return xml;
    }
}
