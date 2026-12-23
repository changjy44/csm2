using System.Drawing;
using System.Threading.Tasks;
using Esri.ArcGISRuntime.Geometry;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class LinePreset : MobilePreset<MultilayerPolylineSymbol>
{
    internal LinePreset(SymbolStyleSearchResult entry) : base(entry) { }

    public override double PreviewWidth => 76;

    // ArcGIS swatch geometry is in DIPs relative to the center of the bitmap.
    // Leave space at both ends for arrowheads and other endpoint markers.
    private static readonly Polyline Sample = new(new[] { new MapPoint(-30, -9), new MapPoint(30, 9) });

    protected override Task<RuntimeImage> CreateSwatchAsync(Symbol symbol)
    {
        var line = (MultilayerPolylineSymbol)symbol;
        var background = line.Color.GetBrightness() > 0.7 ? Color.FromArgb(49, 69, 83) : Color.Transparent;
        return line.CreateSwatchAsync(152, 88, 192f, background, Sample);
    }
}
