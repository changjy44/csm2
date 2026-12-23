using System.Threading.Tasks;
using Esri.ArcGISRuntime.Symbology;
using SingaporeMap.Store;

namespace SingaporeMap;

public sealed class TextPreset : SymbolPreset
{
    private readonly string json;
    public override string Name { get; }
    public override string Category { get; }

    internal TextPreset(string name, string category, string json)
    {
        Name = name;
        Category = category;
        this.json = json;
    }

    internal TextSymbol CreateSymbol(string text, double? storeSize = null) =>
        MobileTextStyles.Create(json, text, storeSize);

    protected override Task<Symbol> CreatePreviewSymbolAsync() =>
        Task.FromResult<Symbol>(CreateSymbol("Aa"));
}
