using System;
using System.Drawing;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.Symbology;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;
using MediaColor = System.Windows.Media.Color;

namespace SingaporeMap;

public sealed class PointStyleViewModel : BindableBase
{
    internal Graphic Graphic { get; }
    public Symbol Symbol => Graphic.Symbol!;
    public DelegateCommand<PointPreset> ApplyPresetCommand { get; }
    private Color color;

    internal PointStyleViewModel(Graphic graphic)
    {
        Graphic = graphic;
        color = Symbol is SimpleMarkerSymbol marker ? marker.Color : ((MultilayerPointSymbol)Symbol).Color;
        ApplyPresetCommand = new DelegateCommand<PointPreset>(ApplyPreset);
    }

    private void ApplyPreset(PointPreset preset)
    {
        if (preset?.Ready != true) return;
        var marker = preset.CreateSymbol();
        Graphic.Symbol = marker;
        color = marker.Color;
        RaisePropertyChanged(nameof(Symbol));
        RaisePropertyChanged(nameof(Size));
        RaisePropertyChanged(nameof(Swatch));
    }

    // SpinEdit uses decimals. ArcGIS marker sizes are device-independent pixels.
    public decimal Size
    {
        get => RoundPoints((decimal)(SizeInDips / StoreSymbols.DipsPerPoint));
        set
        {
            value = RoundPoints(value);
            if (value > 0 && value != Size)
                SizeInDips = (double)value * StoreSymbols.DipsPerPoint;
        }
    }

    private static decimal RoundPoints(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    internal static double RoundSizeInDips(double size) =>
        (double)RoundPoints((decimal)(size / StoreSymbols.DipsPerPoint)) * StoreSymbols.DipsPerPoint;

    internal double SizeInDips
    {
        get => Symbol is SimpleMarkerSymbol marker ? marker.Size : ((MultilayerPointSymbol)Symbol).Size;
        set
        {
            if (Symbol is SimpleMarkerSymbol marker) marker.Size = value;
            else ((MultilayerPointSymbol)Symbol).Size = value;
            RaisePropertyChanged(nameof(Size));
        }
    }

    public MediaColor Swatch
    {
        get => MediaColor.FromRgb(color.R, color.G, color.B);
        set
        {
            if (value == Swatch) return;
            color = Color.FromArgb(color.IsEmpty ? 255 : color.A, value.R, value.G, value.B);
            if (Symbol is SimpleMarkerSymbol marker) marker.Color = color;
            else ((MultilayerPointSymbol)Symbol).Color = color;
            RaisePropertyChanged(nameof(Swatch));
        }
    }
}
