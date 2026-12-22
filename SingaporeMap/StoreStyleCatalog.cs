using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

internal sealed class StoreStyleCatalog(ILookup<string, SymbolStyleSearchResult> entries,
    TextStyleCatalog labels)
{
    // Only this particular text-transcoded SQLite file needs the reconstructed copy.
    private const string DamagedFileHash = "F9E3B55CE4F73C29E9B48901CC04F7DB71F4C6F484542AD088036A3FECC5DDC1";

    public static async Task<StoreStyleCatalog> OpenAsync(string path)
    {
        await using (var stream = File.OpenRead(path))
        {
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream)) == DamagedFileHash)
                path = Path.Combine(Path.GetDirectoryName(path)!, "Styles.recovered.stylx");
        }

        var style = await SymbolStyle.OpenAsync(path);
        var results = await style.SearchSymbolsAsync(new SymbolStyleSearchParameters());
        var labels = await Task.Run(() => TextStyleCatalog.Read(path));
        return new StoreStyleCatalog(results.ToLookup(r => r.Name.Trim(), StringComparer.OrdinalIgnoreCase), labels);
    }

    public async Task<Symbol> CreateAsync(Geometry geometry, GraphicStyles? styles)
    {
        if (styles?.SymbolStyles?.Name is not string name)
            return StoreSymbols.Create(geometry, styles);

        name = name.Trim();
        if (geometry is MapPoint && !string.IsNullOrWhiteSpace(styles.BasicStyles?.Text))
            return labels.Create(name, styles.BasicStyles.Text);

        var fallback = geometry switch
        {
            MapPoint => "Triangle 1",
            Polyline => "Line with 1 Marker",
            _ => "Extent Hollow"
        };
        // Fetch a fresh symbol for each graphic so edits cannot affect its peers.
        foreach (var candidate in entries[name].Concat(entries[fallback]))
        {
            var symbol = await candidate.GetSymbolAsync();
            if (geometry switch
            {
                MapPoint => symbol is MultilayerPointSymbol or MarkerSymbol and not TextSymbol,
                Polyline => symbol is MultilayerPolylineSymbol or LineSymbol,
                Polygon => symbol is MultilayerPolygonSymbol or FillSymbol,
                _ => false
            }) return symbol;
        }
        throw new InvalidDataException($"Styles.stylx has no compatible symbol for '{name}' or '{fallback}'.");
    }
}
