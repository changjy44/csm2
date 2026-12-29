using System.Drawing;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class PointStyleViewModel : GraphicStyleViewModel
{
    public override string Title => "Point style";
    public Symbol Symbol => Graphic.Symbol!;
    public DelegateCommand<PointPreset> ApplyPresetCommand { get; }
    private Color color;

    internal PointStyleViewModel(Graphic graphic) : base(graphic)
    {
        color = Symbol is SimpleMarkerSymbol marker ? marker.Color : ((MultilayerPointSymbol)Symbol).Color;
        ApplyPresetCommand = new DelegateCommand<PointPreset>(ApplyPreset);
    }

    private void ApplyPreset(PointPreset preset)
    {
        if (preset?.Ready != true) return;
        BeforeEdit();
        var marker = preset.CreateSymbol();
        Graphic.Symbol = marker;
        color = marker.Color;
        SelectedPreset = preset;
        RaisePropertyChanged(nameof(Symbol));
        RaisePropertyChanged(nameof(Size));
        RaisePropertyChanged(nameof(Swatch));
    }

    internal override double SizeInDips
    {
        get => Symbol is SimpleMarkerSymbol marker ? marker.Size : ((MultilayerPointSymbol)Symbol).Size;
        set
        {
            if (Symbol is SimpleMarkerSymbol marker) marker.Size = value;
            else ((MultilayerPointSymbol)Symbol).Size = value;
            RaisePropertyChanged(nameof(Size));
        }
    }

    protected override Color SymbolColor
    {
        get => color;
        set
        {
            color = value;
            if (Symbol is SimpleMarkerSymbol marker) marker.Color = color;
            else ((MultilayerPointSymbol)Symbol).Color = color;
        }
    }
}
