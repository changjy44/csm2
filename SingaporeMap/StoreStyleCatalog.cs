using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal sealed class StoreStyleCatalog
{
    // Mobile style ITEMS.CLASS identifiers. Names can repeat across classes.
    private enum Kind { Point = 3, Line, Polygon, Text }
    private readonly Dictionary<string, Func<Task<Symbol?>>> symbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> labels = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<StoreStyleCatalog> OpenAsync(string path)
    {
        var catalog = new StoreStyleCatalog();
        var header = new byte[16];
        await using (var file = File.OpenRead(path))
            await file.ReadExactlyAsync(header);

        // This export was converted to text, replacing SQLite's NUL bytes with spaces.
        if (header.AsSpan().SequenceEqual("SQLite format 3 "u8))
        {
            await Task.Run(() => catalog.ReadTranscodedFile(path));
            return catalog;
        }

        var style = await SymbolStyle.OpenAsync(path);
        foreach (var item in await style.SearchSymbolsAsync(new SymbolStyleSearchParameters()))
            catalog.symbols.TryAdd($"{item.SymbolClass}:{item.Name.Trim()}", async () => await item.GetSymbolAsync());
        await Task.Run(() => MobileTextStyles.Read(path, catalog.labels));
        return catalog;
    }

    private void ReadTranscodedFile(string path)
    {
        var source = File.ReadAllText(path);
        // Only accept intact CIM records whose trailing Name_Category_Class key
        // agrees with the record's class and category/name prefix.
        const string pattern = """([\x03-\x06])([^\x00-\x1f{]{1,600})(?=\{"type":"CIM(?:Point|Line|Polygon|Text)Symbol")""";
        foreach (Match row in Regex.Matches(source, pattern))
        {
            var kind = (Kind)row.Value[0];
            int start = row.Index + row.Length;
            int end = source.IndexOf("} ", start, StringComparison.Ordinal);
            if (end < 0) continue;
            var key = Regex.Match(source.Substring(end + 2, Math.Min(512, source.Length - end - 2)),
                @"^([^_\p{C}]+)_([^_\p{C}]*)_" + (int)kind);
            if (!key.Success) continue;
            var name = key.Groups[1].Value;
            if (!row.Groups[2].Value.StartsWith(key.Groups[2].Value + name, StringComparison.Ordinal)) continue;
            var json = source[start..(end + 1)];
            try { using var document = JsonDocument.Parse(json); }
            catch (JsonException) { continue; } // Fragmented SQLite records cannot be read reliably.
            if (kind == Kind.Text) labels.TryAdd(name.Trim(), json);
            else symbols.TryAdd($"{(int)kind}:{name.Trim()}", () => Task.FromResult(Symbol.FromJson(json)));
        }
    }

    public async Task<Symbol> CreateAsync(Geometry geometry, GraphicStyles? styles)
    {
        if (styles?.SymbolStyles?.Name is not string name)
            return StoreSymbols.Create(geometry, styles);

        name = name.Trim();
        if (geometry is MapPoint && !string.IsNullOrWhiteSpace(styles.BasicStyles?.Text))
        {
            if (labels.TryGetValue(name, out var json) || labels.TryGetValue("Title (serif)", out json))
                return MobileTextStyles.Create(json, styles.BasicStyles.Text);
            throw new InvalidDataException($"Copy2.stylx has no text style for '{name}' or 'Title (serif)'.");
        }
        var (kind, fallback) = geometry switch
        {
            MapPoint => (Kind.Point, "Triangle 1"),
            Polyline => (Kind.Line, "Line with 1 Marker"),
            _ => (Kind.Polygon, "Extent Hollow")
        };
        // Each graphic gets its own symbol so edits do not change other graphics.
        foreach (var candidate in new[] { name, fallback })
            if (symbols.TryGetValue($"{(int)kind}:{candidate}", out var create) && await create() is { } symbol)
                return symbol;
        throw new InvalidDataException($"Copy2.stylx has no {kind} symbol for '{name}' or '{fallback}'.");
    }
}
