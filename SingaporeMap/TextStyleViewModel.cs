using System.Drawing;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;

namespace SingaporeMap;

public sealed class TextStyleViewModel : GraphicStyleViewModel
{
    private TextSymbol symbol;
    private string text;

    internal TextStyleViewModel(Graphic graphic, TextSymbol symbol) : base(graphic)
    {
        this.symbol = symbol;
        text = symbol.Text;
        ApplyPresetCommand = new DelegateCommand<TextPreset>(ApplyPreset);
    }

    public override string Title => "Text style";
    public DelegateCommand<TextPreset> ApplyPresetCommand { get; }

    private void ApplyPreset(TextPreset preset)
    {
        if (preset == null) return;
        BeforeEdit();
        var replacement = preset.CreateSymbol(symbol.Text);
        replacement.Angle = symbol.Angle;
        Graphic.Symbol = replacement;
        symbol = replacement;
        SelectedPreset = preset;
        RaisePropertyChanged(nameof(Size));
        RaisePropertyChanged(nameof(Swatch));
    }

    internal override double SizeInDips
    {
        get => symbol.Size;
        set
        {
            symbol.Size = value;
            RaisePropertyChanged(nameof(Size));
        }
    }

    protected override Color SymbolColor
    {
        get => symbol.Color;
        set => symbol.Color = value;
    }

    public bool IsBlank => string.IsNullOrWhiteSpace(text);

    public string Text
    {
        get => text;
        set
        {
            if (text == value) return;
            text = value;
            // Keep the label selectable while its replacement is being typed.
            if (!IsBlank && symbol.Text != text)
            {
                BeforeEdit(nameof(Text));
                symbol.Text = text;
            }
            RaisePropertyChanged(nameof(Text));
            RaisePropertyChanged(nameof(IsBlank));
        }
    }
}
