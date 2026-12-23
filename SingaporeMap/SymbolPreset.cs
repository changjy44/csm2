using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public abstract class SymbolPreset : BindableBase
{
    private bool loading;
    private BitmapImage? preview;
    public abstract string Name { get; }
    public abstract string Category { get; }
    public virtual double PreviewWidth => 44;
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

    protected virtual Task<RuntimeImage> CreateSwatchAsync(Symbol symbol)
    {
        var background = symbol is TextSymbol text && text.Color.GetBrightness() > 0.7
            ? System.Drawing.Color.FromArgb(49, 69, 83) : System.Drawing.Color.Transparent;
        return symbol.CreateSwatchAsync(background, 192);
    }

    private async Task LoadAsync()
    {
        loading = true;
        try
        {
            var symbol = await CreatePreviewSymbolAsync();
            var image = await CreateSwatchAsync(symbol);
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

// Keep an unedited template for each visible gallery entry. Each click creates
// an independent symbol, including when reapplying a preset after manual edits.
public abstract class MobilePreset<T> : SymbolPreset where T : Symbol
{
    private readonly SymbolStyleSearchResult entry;
    private T? template;

    internal MobilePreset(SymbolStyleSearchResult entry) => this.entry = entry;

    public override string Name => entry.Name;
    public override string Category => entry.Category;
    internal string Key => entry.Key;

    protected override async Task<Symbol> CreatePreviewSymbolAsync() =>
        template = (T)await entry.GetSymbolAsync();

    internal T CreateSymbol() => (T)template!.Clone();
}
