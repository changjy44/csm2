using System.Threading.Tasks;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

public sealed class PointPreset : SymbolPreset
{
    private readonly SymbolStyleSearchResult entry;
    private MultilayerPointSymbol? template;

    internal PointPreset(SymbolStyleSearchResult entry) => this.entry = entry;

    public override string Name => entry.Name;
    public override string Category => entry.Category;
    internal string Key => entry.Key;

    protected override async Task<Symbol> CreatePreviewSymbolAsync() =>
        template = (MultilayerPointSymbol)await entry.GetSymbolAsync();

    internal MultilayerPointSymbol CreateSymbol() => (MultilayerPointSymbol)template!.Clone();
}
