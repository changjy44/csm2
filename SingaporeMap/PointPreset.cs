using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

public sealed class PointPreset : BindableBase
{
    private readonly SymbolStyleSearchResult entry;
    private MultilayerPointSymbol? template;
    private bool loading;

    internal PointPreset(SymbolStyleSearchResult entry) => this.entry = entry;

    public string Name => entry.Name;
    public string Category => entry.Category;
    public bool Ready => template != null;
    public BitmapImage? Preview
    {
        get
        {
            // Virtualized rows request the image only when they come into view.
            if (!loading && preview == null) _ = LoadAsync();
            return preview;
        }
    }
    private BitmapImage? preview;

    internal MultilayerPointSymbol CreateSymbol() => (MultilayerPointSymbol)template!.Clone();

    private async Task LoadAsync()
    {
        loading = true;
        try
        {
            var symbol = (MultilayerPointSymbol)await entry.GetSymbolAsync();
            var image = await symbol.CreateSwatchAsync(192);
            using var stream = await image.GetEncodedBufferAsync();
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            preview = bitmap;
            template = symbol;
            RaisePropertyChanged(nameof(Preview));
            RaisePropertyChanged(nameof(Ready));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Could not preview point preset {0}: {1}", Name, ex.Message);
        }
        finally { loading = false; }
    }
}
