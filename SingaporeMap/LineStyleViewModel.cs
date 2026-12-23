using System.Drawing;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class LineStyleViewModel : GraphicStyleViewModel
{
    internal LineStyleViewModel(Graphic graphic) : base(graphic) { }

    public override string Title => "Line style";
    public override string SizeLabel => "Width (pt)";

    // Edit the symbol in place to retain its layers, dashes and endpoint markers.
    internal override double SizeInDips
    {
        get => Graphic.Symbol is LineSymbol line ? line.Width : ((MultilayerPolylineSymbol)Graphic.Symbol!).Width;
        set
        {
            if (Graphic.Symbol is LineSymbol line) line.Width = value;
            else ((MultilayerPolylineSymbol)Graphic.Symbol!).Width = value;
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
