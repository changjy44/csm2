using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal sealed class MobileStyleCatalog(ILookup<string, SymbolStyleSearchResult> symbols,
    IReadOnlyDictionary<string, string> labels)
{
    private const string PointClass = "3";

    public PointPreset[][] PointRows { get; } = symbols.SelectMany(group => group)
        .Where(entry => entry.SymbolClass == PointClass)
        .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
        .ThenBy(entry => entry.Category, StringComparer.OrdinalIgnoreCase)
        .Select(entry => new PointPreset(entry))
        .Chunk(3).ToArray();

    public static async Task<MobileStyleCatalog> OpenAsync(string path)
    {
        var style = await SymbolStyle.OpenAsync(path);
        var results = await style.SearchSymbolsAsync(new SymbolStyleSearchParameters());
        var labels = await Task.Run(() => MobileTextStyles.Read(path));
        return new MobileStyleCatalog(results.ToLookup(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase), labels);
    }

    public async Task<Symbol> CreateAsync(Geometry geometry, GraphicStyles? styles)
    {
        if (styles?.SymbolStyles?.Name is not string name)
            return StoreSymbols.Create(geometry, styles);

        name = name.Trim();
        if (geometry is MapPoint && !string.IsNullOrWhiteSpace(styles.BasicStyles?.Text))
        {
            if (labels.TryGetValue(name, out var json) || labels.TryGetValue("Title (serif)", out json))
                return MobileTextStyles.Create(json, styles.BasicStyles.Text, styles.BasicStyles.BasicFillStyles?.Size);
            throw new InvalidDataException($"MobileStyles.stylx has no text style for '{name}' or 'Title (serif)'.");
        }

        // A name can occur in several mobile style classes.
        var (symbolClass, fallback) = geometry switch
        {
            MapPoint => (PointClass, "Triangle 1"),
            Polyline => ("4", "Line with 1 Marker"),
            Polygon => ("5", "Extent Hollow"),
            _ => throw new NotSupportedException($"Unsupported store geometry {geometry.GetType().Name}.")
        };
        var entry = symbols[name].Concat(symbols[fallback]).FirstOrDefault(s => s.SymbolClass == symbolClass)
            ?? throw new InvalidDataException($"MobileStyles.stylx has no compatible symbol for '{name}' or '{fallback}'.");
        // Keep symbols independent so rotating or resizing one graphic cannot edit a peer.
        var symbol = await entry.GetSymbolAsync();
        if (symbol is MultilayerPointSymbol point && styles.BasicStyles?.BasicFillStyles?.Size is double size && size > 0)
            point.Size = size * StoreSymbols.DipsPerPoint;
        return symbol;
    }
}
