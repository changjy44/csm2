using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal sealed class MobileStyleCatalog(ILookup<string, SymbolStyleSearchResult> symbols,
    IReadOnlyList<TextPreset> labels)
{
    private const string PointClass = "3";
    private const string LineClass = "4";
    private const string PolygonClass = "5";
    private readonly ILookup<string, TextPreset> textByName =
        labels.ToLookup(label => label.Name, StringComparer.OrdinalIgnoreCase);

    public TextPreset[][] TextRows { get; } = labels
        .OrderBy(label => label.Name, StringComparer.OrdinalIgnoreCase)
        .ThenBy(label => label.Category, StringComparer.OrdinalIgnoreCase)
        .Chunk(3).ToArray();

    public PointPreset[][] PointRows { get; } = Rows(symbols, PointClass, entry => new PointPreset(entry));
    public LinePreset[][] LineRows { get; } = Rows(symbols, LineClass, entry => new LinePreset(entry));
    public PolygonPreset[][] PolygonRows { get; } = Rows(symbols, PolygonClass, entry => new PolygonPreset(entry));

    private static T[][] Rows<T>(ILookup<string, SymbolStyleSearchResult> entries, string symbolClass,
        Func<SymbolStyleSearchResult, T> create) => entries.SelectMany(group => group)
            .Where(entry => entry.SymbolClass == symbolClass)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Category, StringComparer.OrdinalIgnoreCase)
            .Select(create).Chunk(3).ToArray();

    public static async Task<MobileStyleCatalog> OpenAsync(string path)
    {
        var style = await SymbolStyle.OpenAsync(path);
        var results = await style.SearchSymbolsAsync(new SymbolStyleSearchParameters());
        var labels = await Task.Run(() => MobileTextStyles.Read(path));
        return new MobileStyleCatalog(results.ToLookup(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase), labels);
    }

    public async Task<(Symbol Symbol, SymbolPreset? Preset)> CreateAsync(Geometry geometry, GraphicStyles? styles)
    {
        if (styles?.SymbolStyles?.Name is not string name)
            return (StoreSymbols.Create(geometry, styles), null);

        name = name.Trim();
        if (geometry is MapPoint && !string.IsNullOrWhiteSpace(styles.BasicStyles?.Text))
        {
            var preset = textByName[name].OrderByDescending(p => styles.IsSnapshot && p.Category == styles.SymbolStyles.Category)
                .FirstOrDefault() ?? textByName["Title (serif)"].FirstOrDefault();
            if (preset != null)
                return (preset.CreateSymbol(styles.BasicStyles.Text, styles.BasicStyles.BasicFillStyles?.Size), preset);
            throw new InvalidDataException($"MobileStyles.stylx has no text style for '{name}' or 'Title (serif)'.");
        }

        // A name can occur in several mobile style classes.
        var (symbolClass, fallback) = geometry switch
        {
            MapPoint => (PointClass, "Triangle 1"),
            Polyline => (LineClass, "Line with 1 Marker"),
            Polygon => (PolygonClass, "Extent Hollow"),
            _ => throw new NotSupportedException($"Unsupported store geometry {geometry.GetType().Name}.")
        };
        var entry = symbols[name].OrderByDescending(s => styles.IsSnapshot && s.Category == styles.SymbolStyles.Category)
            .Concat(symbols[fallback]).FirstOrDefault(s => s.SymbolClass == symbolClass)
            ?? throw new InvalidDataException($"MobileStyles.stylx has no compatible symbol for '{name}' or '{fallback}'.");
        // Keep symbols independent so rotating or resizing one graphic cannot edit a peer.
        var symbol = await entry.GetSymbolAsync();
        if (symbol is MultilayerPointSymbol point && styles.BasicStyles?.BasicFillStyles?.Size is double size && size > 0)
            point.Size = size * StoreSymbols.DipsPerPoint;
        if (symbol is MultilayerPolylineSymbol line && styles.BasicStyles?.BasicLineStyles?.Width is double width && width > 0)
            symbol = LineWidths.Set(line, width * StoreSymbols.DipsPerPoint);
        if (symbol is MultilayerPolygonSymbol polygon && styles.BasicStyles?.BasicLineStyles?.Width is double outline && outline >= 0)
            PolygonOutline.SetWidth(polygon, outline * StoreSymbols.DipsPerPoint);
        SymbolPreset? applied = geometry switch
        {
            MapPoint => PointRows.SelectMany(row => row).First(p => p.Key == entry.Key),
            Polyline => LineRows.SelectMany(row => row).First(p => p.Key == entry.Key),
            Polygon => PolygonRows.SelectMany(row => row).First(p => p.Key == entry.Key),
            _ => null
        };
        return (symbol, applied);
    }
}
