using System;
using System.Drawing;
using DevExpress.Mvvm;
using Esri.ArcGISRuntime.UI;
using SingaporeMap.Store;
using MediaColor = System.Windows.Media.Color;

namespace SingaporeMap;

public abstract class GraphicStyleViewModel(Graphic graphic) : BindableBase
{
    internal Graphic Graphic { get; } = graphic;
    public abstract string Title { get; }
    internal abstract double SizeInDips { get; set; }
    protected abstract Color SymbolColor { get; set; }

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

    public MediaColor Swatch
    {
        get
        {
            var color = SymbolColor;
            return MediaColor.FromRgb(color.R, color.G, color.B);
        }
        set
        {
            if (value == Swatch) return;
            var color = SymbolColor;
            SymbolColor = Color.FromArgb(color.IsEmpty ? 255 : color.A, value.R, value.G, value.B);
            RaisePropertyChanged(nameof(Swatch));
        }
    }
}
