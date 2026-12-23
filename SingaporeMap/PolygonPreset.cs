using System.Drawing;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class PolygonPreset : MobilePreset<MultilayerPolygonSymbol>
{
    internal PolygonPreset(SymbolStyleSearchResult entry) : base(entry) { }

    public override double PreviewWidth => 68;

    // Leave room for strokes on all sides and enough interior for repeating fills.
    private static readonly Polygon Sample = new(new[]
    {
        new MapPoint(-27, 16), new MapPoint(27, 16),
        new MapPoint(27, -16), new MapPoint(-27, -16)
    });

    protected override Task<RuntimeImage> CreateSwatchAsync(Symbol symbol) =>
        symbol.CreateSwatchAsync(136, 88, 192f, Color.Transparent, Sample);
}
