using System.Drawing;
using System.Linq;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;
using MediaColor = System.Windows.Media.Color;

namespace SingaporeMap;

public sealed class PolygonStyleViewModel : GraphicStyleViewModel
{
    internal PolygonStyleViewModel(Graphic graphic) : base(graphic) { }

    public override string Title => "Polygon style";
    public override string SizeLabel => "Outline width (pt)";
    public override string ColorLabel => "Outline color";

    private Symbol Symbol => Graphic.Symbol!;
    private MultilayerPolygonSymbol Polygon => (MultilayerPolygonSymbol)Symbol;

    internal override double SizeInDips
    {
        get => PolygonOutline.Width(Symbol);
        set
        {
            PolygonOutline.SetWidth(Symbol, value);
            RaisePropertyChanged(nameof(Size));
        }
    }

    protected override Color SymbolColor
    {
        get => Symbol is SimpleFillSymbol fill ? fill.Outline?.Color ?? Color.Empty :
            Polygon.SymbolLayers.OfType<SolidStrokeSymbolLayer>().LastOrDefault()?.Color ?? Color.Empty;
        set
        {
            if (SizeInDips == 0) SizeInDips = StoreSymbols.DipsPerPoint;
            if (Symbol is SimpleFillSymbol fill) fill.Outline!.Color = value;
            else
                foreach (var stroke in Polygon.SymbolLayers.OfType<SolidStrokeSymbolLayer>())
                    stroke.Color = value;
        }
    }

    private Color CurrentFill => Symbol is SimpleFillSymbol fill ? fill.Color : Polygon.Color;

    public MediaColor FillSwatch
    {
        get
        {
            var color = CurrentFill;
            return color.A == 0 ? System.Windows.Media.Colors.Transparent :
                MediaColor.FromRgb(color.R, color.G, color.B);
        }
        set
        {
            if (value == FillSwatch) return;
            var original = CurrentFill;
            var color = Color.FromArgb(original.A == 0 ? 255 : original.A, value.R, value.G, value.B);
            if (Symbol is SimpleFillSymbol fill)
            {
                if (fill.Style == SimpleFillSymbolStyle.Null) fill.Style = SimpleFillSymbolStyle.Solid;
                fill.Color = color;
            }
            else if (Polygon.SymbolLayers.All(layer => layer is StrokeSymbolLayer))
            {
                // Runtime draws layer zero underneath the existing outline.
                Polygon.SymbolLayers.Insert(0, new SolidFillSymbolLayer(color));
            }
            else Polygon.Color = color;
            RaisePropertyChanged(nameof(FillSwatch));
        }
    }
}
