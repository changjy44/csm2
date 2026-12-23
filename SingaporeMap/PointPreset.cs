using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

public sealed class PointPreset : MobilePreset<MultilayerPointSymbol>
{
    internal PointPreset(SymbolStyleSearchResult entry) : base(entry) { }
}
