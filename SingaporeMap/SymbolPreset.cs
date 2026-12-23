using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap;

public abstract class SymbolPreset : BindableBase
{
    private bool loading;
    private BitmapImage? preview;
    public abstract string Name { get; }
    public abstract string Category { get; }
    public bool Ready => preview != null;
    public BitmapImage? Preview
    {
        get
        {
            // Virtualized rows request the image only when they come into view.
            if (!loading && preview == null) _ = LoadAsync();
            return preview;
        }
    }
    protected abstract Task<Symbol> CreatePreviewSymbolAsync();

    private async Task LoadAsync()
    {
        loading = true;
        try
        {
            var symbol = await CreatePreviewSymbolAsync();
            var background = symbol is TextSymbol text && text.Color.GetBrightness() > 0.7
                ? System.Drawing.Color.FromArgb(49, 69, 83) : System.Drawing.Color.Transparent;
            var image = await symbol.CreateSwatchAsync(background, 192);
            using var stream = await image.GetEncodedBufferAsync();
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            preview = bitmap;
            RaisePropertyChanged(nameof(Preview));
            RaisePropertyChanged(nameof(Ready));
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Could not preview preset {0}: {1}", Name, ex.Message);
        }
        finally { loading = false; }
    }
}
