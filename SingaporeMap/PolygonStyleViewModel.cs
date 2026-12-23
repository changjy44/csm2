using System.Drawing;
using System.Linq;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using MediaColor = System.Windows.Media.Color;

namespace SingaporeMap;

public sealed class PolygonStyleViewModel : GraphicStyleViewModel
{
    internal PolygonStyleViewModel(Graphic graphic) : base(graphic)
    {
        ApplyPresetCommand = new DelegateCommand<PolygonPreset>(ApplyPreset);
    }

    public DelegateCommand<PolygonPreset> ApplyPresetCommand { get; }

    private void ApplyPreset(PolygonPreset preset)
    {
        if (preset?.Ready != true) return;
        Graphic.Symbol = preset.CreateSymbol();
        SelectedPreset = preset;
        RaisePropertyChanged(nameof(Size));
        RaisePropertyChanged(nameof(Swatch));
        RaisePropertyChanged(nameof(FillSwatch));
    }

    public override string Title => "Polygon style";
    public override string SizeLabel => "Outline width (pt)";
    public override decimal MinimumSize => 0m;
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
            RaisePropertyChanged(nameof(Swatch));
        }
    }

    protected override Color SymbolColor
    {
        get => Symbol is SimpleFillSymbol fill ? fill.Outline?.Color ?? Color.Empty :
            Polygon.SymbolLayers.OfType<SolidStrokeSymbolLayer>().LastOrDefault()?.Color ?? Color.Empty;
        set
        {
            if (Symbol is SimpleFillSymbol fill)
            {
                fill.Outline ??= new SimpleLineSymbol(SimpleLineSymbolStyle.Null, value, 0);
                fill.Outline.Color = value;
            }
            else if (!Polygon.SymbolLayers.OfType<SolidStrokeSymbolLayer>().Any())
                Polygon.SymbolLayers.Add(new SolidStrokeSymbolLayer(1, value) { IsEnabled = false });
            else
                foreach (var stroke in Polygon.SymbolLayers.OfType<SolidStrokeSymbolLayer>())
                    stroke.Color = value;
        }
    }

    private Color CurrentFill
    {
        get
        {
            if (Symbol is SimpleFillSymbol fill) return fill.Color;
            var color = Polygon.Color;
            // Mixed patterns may have no consensus color. Show their solid base.
            return color.A != 0 ? color :
                Polygon.SymbolLayers.OfType<SolidFillSymbolLayer>().FirstOrDefault()?.Color ?? color;
        }
    }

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
