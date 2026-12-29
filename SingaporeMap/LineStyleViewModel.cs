using System.Drawing;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class LineStyleViewModel : GraphicStyleViewModel
{
    internal LineStyleViewModel(Graphic graphic) : base(graphic)
    {
        ApplyPresetCommand = new DelegateCommand<LinePreset>(ApplyPreset);
    }

    public DelegateCommand<LinePreset> ApplyPresetCommand { get; }

    private void ApplyPreset(LinePreset preset)
    {
        if (preset?.Ready != true) return;
        BeforeEdit();
        Graphic.Symbol = preset.CreateSymbol();
        SelectedPreset = preset;
        RaisePropertyChanged(nameof(Size));
        RaisePropertyChanged(nameof(Swatch));
    }

    public override string Title => "Line style";
    public override string SizeLabel => "Width (pt)";

    // Edit the symbol in place to retain its layers, dashes and endpoint markers.
    internal override double SizeInDips
    {
        get => Graphic.Symbol is LineSymbol line ? line.Width : LineWidths.Get((MultilayerPolylineSymbol)Graphic.Symbol!);
        set
        {
            if (Graphic.Symbol is LineSymbol line) line.Width = value;
            else Graphic.Symbol = LineWidths.Set((MultilayerPolylineSymbol)Graphic.Symbol!, value);
            RaisePropertyChanged(nameof(Size));
        }
    }

    protected override Color SymbolColor
    {
        get => Graphic.Symbol is LineSymbol line ? line.Color : ((MultilayerPolylineSymbol)Graphic.Symbol!).Color;
        set
        {
            if (Graphic.Symbol is LineSymbol line) line.Color = value;
            else ((MultilayerPolylineSymbol)Graphic.Symbol!).Color = value;
        }
    }
}
