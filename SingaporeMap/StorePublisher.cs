using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace SingaporeMap.Store;

public static class StorePublisher
{
    public static async Task<int> PublishAsync(string directory)
    {
        var local = Path.Combine(directory, "local.json");
        var target = Path.Combine(directory, "store.json");
        if (!File.Exists(local)) throw new InvalidDataException("Save to local.json before publishing.");
        var items = await StoreReader.ReadAsync(local).ConfigureAwait(false);
        if (items.Length == 0) throw new InvalidDataException("No saved graphics to publish.");

        var converter = new StoreXmlConverter();
        var previous = File.Exists(target)
            ? StoreReader.ReadElements(await File.ReadAllTextAsync(target).ConfigureAwait(false), target)
            : [];
        var originals = previous.Select(element =>
        {
            if (element.XmlSerialData is not string xml) return null;
            var root = XElement.Parse(xml);
            var geometry = StoreReader.Parse(root);
            converter.AddReference(geometry.Wkid, root.Element("SpatialReference")!);
            return geometry;
        }).ToArray();

        var elements = items.Select((item, index) =>
        {
            try
            {
                // Preserve the exact source spelling, precision and optional Engine metadata.
                var xml = index < originals.Length && originals[index] is { } source && Matches(source, item)
                    ? previous[index].XmlSerialData : converter.ToXml(item);
                return new StoreReader.Element(null, item.Styles, xml);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"local.json DataElements[{index}]: {ex.Message}", ex);
            }
        }).ToArray();
        await StoreWriter.WriteFileAsync(target, new StoreReader.StoreFile(elements)).ConfigureAwait(false);
        return elements.Length;
    }

    private static bool Matches(StoreGeometry source, StoreGeometry saved)
    {
        if (source.Wkid != saved.Wkid || source.GetType() != saved.GetType()) return false;
        if (source is StorePoint point) return point.Position == ((StorePoint)saved).Position;

        static StoreSegment[][] Parts(StoreGeometry g) =>
            g is StorePolygon polygon ? polygon.Rings : ((StorePolyline)g).Paths;
        var parts = Parts(saved);
        bool SameParts(StoreSegment[][] other) => parts.Length == other.Length &&
            parts.Zip(other).All(pair => pair.First.SequenceEqual(pair.Second));
        if (SameParts(Parts(source))) return true;

        // Runtime reconstructs ellipse centers from axes and endpoints. Compare the
        // exact result of that conversion too, without rounding away small edits.
        return Parts(source).SelectMany(part => part).Any(s => s is Arc) &&
            SameParts(Parts(StoreWriter.CaptureGeometry(StoreGraphics.Convert(source))));
    }
}
