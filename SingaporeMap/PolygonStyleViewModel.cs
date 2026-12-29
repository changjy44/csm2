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
        BeforeEdit();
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
        get => PolygonColors.OutlineColor(Symbol);
        set => PolygonColors.SetOutlineColor(Symbol, value);
    }

    private Color CurrentFill => PolygonColors.FillColor(Symbol);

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
            BeforeEdit(nameof(FillSwatch));
            var original = CurrentFill;
            var color = Color.FromArgb(original.A == 0 ? 255 : original.A, value.R, value.G, value.B);
            PolygonColors.SetFillColor(Symbol, color);
            RaisePropertyChanged(nameof(FillSwatch));
        }
    }
}
